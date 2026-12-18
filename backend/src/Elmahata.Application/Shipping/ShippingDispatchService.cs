using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed class DispatchShippingOrderRequest
{
    [StringLength(100, ErrorMessage = "رقم التتبع يجب ألا يتجاوز ١٠٠ حرف.")]
    public string? TrackingNo { get; init; }
}

public sealed class ShippingDispatchService(IAppDbContext db, StockBranchResolver branches, IShippingRowLocks locks,
    ICurrentUser user, IClock clock, IActivityLogger activity, ISaveConflictDetector conflicts)
{
    public async Task<Result<SaleShipment>> DispatchAsync(long id, int? branchId, DispatchShippingOrderRequest request,
        CancellationToken token)
    {
        if (id <= 0)
        {
            return Result<SaleShipment>.Failure(Error.NotFound("الشحنة غير موجودة.", "shipping_order_not_found"));
        }

        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<SaleShipment>.Failure(branch.Error);
        }

        if (user.UserId is not int actorId)
        {
            return Result<SaleShipment>.Failure(Error.Unauthorized("يجب تسجيل الدخول."));
        }

        var trackingNo = string.IsNullOrWhiteSpace(request.TrackingNo) ? null : request.TrackingNo.Trim();
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await locks.OrdersAsync(branch.Value, [id], token);
        var order = await db.ShippingOrders.SingleOrDefaultAsync(row => row.Id == id && row.BranchId == branch.Value, token);
        if (order is null)
        {
            return Result<SaleShipment>.Failure(Error.NotFound("الشحنة غير موجودة.", "shipping_order_not_found"));
        }

        if (order.Status != ShippingStatus.Ready)
        {
            var dispatch = await db.ShippingEvents.AsNoTracking().SingleOrDefaultAsync(row =>
                row.BranchId == branch.Value && row.ShippingOrderId == id && row.EventType == ShippingEventKind.Dispatched, token);
            return dispatch is not null && dispatch.ExternalReference == trackingNo
                ? Result<SaleShipment>.Success(SaleShipment.FromOrder(order))
                : Result<SaleShipment>.Failure(Error.Conflict(
                    "حالة الشحنة لا تسمح بتسجيل تسليمها للشركة بهذه البيانات.", "shipping_dispatch_unavailable"));
        }

        var from = order.Status;
        var at = clock.UtcNow;
        if (at < order.LastEventAtUtc)
        {
            at = order.LastEventAtUtc;
        }

        order.Status = ShippingLifecycle.Transition(from, ShippingAction.Dispatch);
        order.TrackingNo = trackingNo;
        order.DispatchedAtUtc = at;
        order.LastEventAtUtc = at;
        db.ShippingEvents.Add(new ShippingEvent
        {
            BranchId = order.BranchId,
            ShippingOrderId = order.Id,
            EventType = ShippingEventKind.Dispatched,
            FromStatus = from,
            ToStatus = order.Status,
            OccurredAtUtc = at,
            ActorId = actorId,
            EventKey = "dispatch",
            ExternalReference = trackingNo,
        });
        activity.Add(new ActivityEntry(ActivityActions.ShippingOrderDispatched, ActivityEntityTypes.ShippingOrder,
            order.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actorId, order.BranchId),
            OldValues = new { Status = from },
            NewValues = new { order.Number, order.Status, order.DispatchedAtUtc },
        });

        try
        {
            await db.SaveChangesAsync(token);
            await tx.CommitAsync(token);
        }
        catch (DbUpdateException exception) when (conflicts.Detect(exception) == SaveConflict.DuplicateValue)
        {
            return Result<SaleShipment>.Failure(Error.Conflict(
                "رقم التتبع مستخدم لشحنة أخرى لدى الشركة نفسها.", "shipping_tracking_taken"));
        }

        return Result<SaleShipment>.Success(SaleShipment.FromOrder(order));
    }
}
