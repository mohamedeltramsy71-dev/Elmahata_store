using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public class ShippingRefusalCostsRequest
{
    public decimal? OutboundActual { get; init; }
    public decimal? ReturnActual { get; init; }
}

public sealed class RefuseShippingOrderRequest : ShippingRefusalCostsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record ShippingRefusalDetails(SaleShipment Shipment, long ReturnId, DateTime RefusedAtUtc, string Reason,
    decimal? OutboundActual, decimal? ReturnActual, DateTime? CostsConfirmedAtUtc);

public sealed class ShippingRefusalService(IAppDbContext db, StockBranchResolver branches, ShippingOrderLocks locks,
    CarrierEventLedger carrierLedger, ICurrentUser user, IClock clock, IActivityLogger activity)
{
    public Task<Result<ShippingRefusalDetails>> RefuseAsync(long id, int? branchId, RefuseShippingOrderRequest request,
        CancellationToken token) =>
        string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 500
            ? Task.FromResult(Result<ShippingRefusalDetails>.Failure(Error.Validation("أدخل سبب رفض الشحنة.")))
            : ChangeAsync(id, branchId, request, request.Reason.Trim(), token);

    public Task<Result<ShippingRefusalDetails>> ConfirmCostsAsync(long id, int? branchId, ShippingRefusalCostsRequest request,
        CancellationToken token) => ChangeAsync(id, branchId, request, reason: null, token);

    // The API idempotency transaction includes the event, return case and any carrier entries.
    private async Task<Result<ShippingRefusalDetails>> ChangeAsync(long id, int? branchId, ShippingRefusalCostsRequest request,
        string? reason, CancellationToken token)
    {
        if (id <= 0)
        {
            return Result<ShippingRefusalDetails>.Failure(Error.NotFound("الشحنة غير موجودة.", "shipping_order_not_found"));
        }

        bool bothKnown = request.OutboundActual.HasValue && request.ReturnActual.HasValue;
        if (reason is null && !bothKnown)
        {
            return Result<ShippingRefusalDetails>.Failure(Error.Validation("أدخل التكلفة الفعلية للذهاب والرجوع."));
        }

        RefusalCosts costs;
        try
        {
            costs = new RefusalCosts(request.OutboundActual ?? 0m, request.ReturnActual ?? 0m);
        }
        catch (ArgumentException)
        {
            return Result<ShippingRefusalDetails>.Failure(Error.Validation("أدخل تكاليف صحيحة بمنزلتين عشريتين على الأكثر."));
        }

        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<ShippingRefusalDetails>.Failure(branch.Error);
        }

        if (user.UserId is not int actorId)
        {
            return Result<ShippingRefusalDetails>.Failure(Error.Unauthorized("يجب تسجيل الدخول."));
        }

        var locked = await locks.AcquireAsync(branch.Value, id, token);
        if (locked.IsFailure)
        {
            return Result<ShippingRefusalDetails>.Failure(locked.Error);
        }

        var order = locked.Value;
        var at = clock.UtcNow;
        if (at < order.LastEventAtUtc)
        {
            at = order.LastEventAtUtc;
        }

        ShipmentReturn shipmentReturn;
        if (reason is not null)
        {
            if (order.Status != ShippingStatus.Dispatched)
            {
                return Result<ShippingRefusalDetails>.Failure(Error.Conflict(
                    "حالة الشحنة لا تسمح بتسجيل الرفض.", "shipping_refusal_unavailable"));
            }

            var from = order.Status;
            order.Status = ShippingLifecycle.Transition(from, ShippingAction.Refuse);
            order.RefusedAtUtc = at;
            order.LastEventAtUtc = at;
            var refused = AddEvent(order, ShippingEventKind.Refused, from, "refused", at, actorId, reason);
            Record(ActivityActions.ShippingOrderRefused, order, actorId, new { order.Number, order.Status }, reason);
            await db.SaveChangesAsync(token);
            await locks.RecordWebEventAsync(order, refused, token);
            shipmentReturn = new ShipmentReturn
            {
                BranchId = order.BranchId, ShippingOrderId = order.Id, RefusalEventId = refused.Id,
                Reason = reason, OutboundActual = request.OutboundActual, ReturnActual = request.ReturnActual,
            };
            db.ShipmentReturns.Add(shipmentReturn);
        }
        else
        {
            var existing = await db.ShipmentReturns.SingleOrDefaultAsync(row =>
                row.BranchId == order.BranchId && row.ShippingOrderId == id, token);
            if (existing is null || order.Status is not (ShippingStatus.ReturnInTransit or ShippingStatus.Inspecting))
            {
                return Result<ShippingRefusalDetails>.Failure(Error.Conflict(
                    "لا توجد حالة رفض مفتوحة لتأكيد التكاليف.", "shipping_refusal_unavailable"));
            }

            if (existing.CostsConfirmedAtUtc.HasValue)
            {
                return existing.OutboundActual == request.OutboundActual && existing.ReturnActual == request.ReturnActual
                    ? Result<ShippingRefusalDetails>.Success(ToDetails(order, existing))
                    : Result<ShippingRefusalDetails>.Failure(Error.Conflict(
                        "تكاليف الرفض معتمدة بالفعل.", "shipping_refusal_costs_already_confirmed"));
            }

            shipmentReturn = existing;
        }

        if (bothKnown)
        {
            shipmentReturn.OutboundActual = costs.OutboundActual;
            shipmentReturn.ReturnActual = costs.ReturnActual;
            shipmentReturn.CostsConfirmedAtUtc = at;
            order.LastEventAtUtc = at;
            var confirmed = AddEvent(order, ShippingEventKind.RefusalCostsConfirmed, order.Status,
                "refusal-costs", at, actorId);
            Record(ActivityActions.ShippingRefusalCostsConfirmed, order, actorId,
                new { costs.OutboundActual, costs.ReturnActual, costs.Total });
            await db.SaveChangesAsync(token);
            await carrierLedger.PostAsync(order, confirmed, token,
                (CarrierEntryKind.OutboundFee, costs.CarrierOutboundEntry), (CarrierEntryKind.ReturnFee, costs.CarrierReturnEntry));
            await locks.RecordWebEventAsync(order, confirmed, token);
        }
        else
        {
            await db.SaveChangesAsync(token);
        }

        return Result<ShippingRefusalDetails>.Success(ToDetails(order, shipmentReturn));
    }

    private ShippingEvent AddEvent(ShippingOrder order, ShippingEventKind kind, ShippingStatus from, string key,
        DateTime at, int actorId, string? reason = null)
    {
        var entry = new ShippingEvent
        {
            BranchId = order.BranchId, ShippingOrderId = order.Id, ActorId = actorId, OccurredAtUtc = at,
            EventType = kind, FromStatus = from, ToStatus = order.Status, EventKey = key, Reason = reason,
        };
        db.ShippingEvents.Add(entry);
        return entry;
    }

    private void Record(string action, ShippingOrder order, int actorId, object values, string? reason = null) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.ShippingOrder, order.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actorId, order.BranchId), NewValues = values, Reason = reason,
        });

    private static ShippingRefusalDetails ToDetails(ShippingOrder order, ShipmentReturn shipmentReturn) => new(
        SaleShipment.FromOrder(order), shipmentReturn.Id, order.RefusedAtUtc!.Value, shipmentReturn.Reason,
        shipmentReturn.OutboundActual, shipmentReturn.ReturnActual, shipmentReturn.CostsConfirmedAtUtc);
}
