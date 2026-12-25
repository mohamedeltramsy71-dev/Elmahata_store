using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Application.Shipping;
using Elmahata.Application.Stock;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class CloseWebShipmentRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record ClosedWebShipment(SaleShipment Shipment, decimal RefundDue, decimal CustomerChargeForReview);

public sealed class WebShipmentClosure(IAppDbContext db, StockBranchResolver branches, ShippingOrderLocks shipments,
    WebReturnStock stock, WebOrderBenefits benefits,
    WebOrderPayments payments, ICurrentUser user, IClock clock)
{
    private static readonly Error Unavailable = Error.Conflict("تعذر إغلاق شحنة الموقع في حالتها الحالية.", "web_shipment_closure_unavailable");

    public async Task<Result<ClosedWebShipment>> CloseAsync(long id, int? branchId, string reason,
        ShippingAction action, CancellationToken token)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Shipment closure requires a transaction.");
        if (user.UserId is not int actor || string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 300)
            return Result<ClosedWebShipment>.Failure(Unavailable);

        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure) return Result<ClosedWebShipment>.Failure(branch.Error);
        int branchKey = branch.Value;
        bool cancellation = action == ShippingAction.Cancel;
        var source = await db.WebFulfillments.AsNoTracking()
            .Include(row => row.Lines).ThenInclude(row => row.Units)
            .SingleOrDefaultAsync(row => row.BranchId == branchKey && row.ShippingOrderId == id, token);
        if (source is null || source.Lines.Count == 0) return Result<ClosedWebShipment>.Failure(Unavailable);

        await stock.LockAsync(source, token);

        var locked = await shipments.AcquireAsync(branchKey, id, token);
        if (locked.IsFailure) return Result<ClosedWebShipment>.Failure(locked.Error);
        var parcel = locked.Value;
        var order = await db.WebOrders.SingleAsync(row => row.BranchId == branchKey && row.Id == source.OrderId, token);
        if (parcel.SourceKind != ShippingSourceKind.Web || parcel.WebOrderKey is not Guid benefitKey ||
            order.Status != WebOrderStatus.Fulfilled ||
            parcel.Status != (cancellation ? ShippingStatus.Ready : ShippingStatus.Inspecting))
            return Result<ClosedWebShipment>.Failure(Unavailable);

        ShipmentReturn? inspection = null;
        decimal charge = 0m;
        if (!cancellation)
        {
            inspection = await db.ShipmentReturns.SingleOrDefaultAsync(row => row.BranchId == branchKey && row.ShippingOrderId == id, token);
            if (inspection is not { ReceivedAtUtc: not null, InspectedAtUtc: not null, CostsConfirmedAtUtc: not null,
                LossBearer: { } bearer, OutboundActual: { } outbound, ReturnActual: { } inbound, SaleReturnId: null, WebCorrectionKey: null })
                return Result<ClosedWebShipment>.Failure(Unavailable);

            charge = bearer == RefusalLossBearer.Customer ? new RefusalCosts(outbound, inbound).Total : 0m;
        }

        var lines = inspection is null
            ? source.Lines.Select(row => new ShipmentReturnLine
            {
                PriceLineId = row.PriceLineId, Quantity = row.Quantity, Disposition = SaleReturnDisposition.Sellable,
                ProductUnitIds = row.Units.Select(unit => unit.ProductUnitId).ToArray(),
            }).ToArray()
            : await db.ShipmentReturnLines.AsNoTracking().Where(row => row.BranchId == branchKey && row.ReturnId == inspection.Id)
                .OrderBy(row => row.Id).ToArrayAsync(token);
        var issued = source.Lines.ToDictionary(row => row.PriceLineId);
        if (lines.Any(row => row.PriceLineId is not long lineId || !issued.ContainsKey(lineId)) ||
            source.Lines.Any(row => lines.Where(line => line.PriceLineId == row.PriceLineId).Sum(line => (long)line.Quantity) != row.Quantity))
            return Result<ClosedWebShipment>.Failure(Unavailable);

        var moves = lines.Select(row => new WebStockReturnLine(issued[row.PriceLineId!.Value], row.Quantity,
            row.Disposition, row.ProductUnitIds, row.Notes)).ToArray();
        var restored = await stock.RestoreAsync(source, moves, reason.Trim(), token);
        if (restored.IsFailure) return Result<ClosedWebShipment>.Failure(restored.Error);

        string correctionKey = cancellation ? $"web-shipment-cancel:{id}" : $"web-shipment-return:{id}";
        var corrected = await benefits.RecordOrderCorrectionAsync(new(new(branchKey, order.AccountId), benefitKey),
            new(correctionKey, Cancelled: true, HasReplacement: false), token);
        if (corrected.IsFailure) return Result<ClosedWebShipment>.Failure(corrected.Error);

        var from = parcel.Status;
        var now = clock.UtcNow;
        var at = now > parcel.LastEventAtUtc ? now : parcel.LastEventAtUtc;
        parcel.Status = ShippingLifecycle.Transition(from, action);
        parcel.LastEventAtUtc = at;
        if (inspection is not null)
        {
            parcel.ReturnedAtUtc = at;
            inspection.WebCorrectionKey = correctionKey;
        }
        db.ShippingEvents.Add(new ShippingEvent
        {
            BranchId = branchKey, ShippingOrderId = id, ActorId = actor, OccurredAtUtc = at,
            EventType = cancellation ? ShippingEventKind.Cancelled : ShippingEventKind.ReturnConfirmed,
            FromStatus = from, ToStatus = parcel.Status, EventKey = cancellation ? "cancelled" : "return-confirmed",
            Reason = reason.Trim(),
        });
        var entry = new WebOrderEvent
        {
            BranchId = branchKey, OrderId = order.Id, AttemptId = source.AttemptId, EventKey = correctionKey,
            Kind = cancellation ? "ShippingCancelled" : "ShippingReturnConfirmed", FromStatus = order.Status,
            ToStatus = WebOrderStatus.Cancelled, ActorKind = WebOrderActorKind.Staff, OccurredAtUtc = at,
            StaffId = actor, Reason = reason.Trim(),
        };
        order.Status = entry.ToStatus;
        db.WebOrderEvents.Add(entry);
        await db.SaveChangesAsync(token);

        if (inspection is not null)
        {
            db.WebRefusalBalances.Add(new WebRefusalBalance
            {
                BranchId = branchKey, ShipmentReturnId = inspection.Id, OrderId = order.Id, ClosureEventId = entry.Id,
                ChargeAmount = charge, AppliedFromPrepayment = Math.Min(charge, parcel.PaidAtDispatch),
            });
        }

        decimal refund = Math.Max(0m, parcel.PaidAtDispatch - charge);
        payments.AddDue(order, entry, refund, WebRefundDueReason.OrderClosed);
        await db.SaveChangesAsync(token);
        return Result<ClosedWebShipment>.Success(new(SaleShipment.FromOrder(parcel), refund, Math.Max(0m, charge - parcel.PaidAtDispatch)));
    }
}
