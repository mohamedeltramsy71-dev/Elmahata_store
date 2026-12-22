using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Application.Shipping;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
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
    ISerialLock serials, IStockRowLock stockLocks, IStockService stock, WebOrderBenefits benefits,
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

        var unitIds = source.Lines.SelectMany(row => row.Units).Select(row => row.ProductUnitId).ToArray();
        var keys = await db.ProductUnits.AsNoTracking().Where(row => row.BranchId == branchKey && unitIds.Contains(row.Id))
            .Select(row => new { row.Serial1, row.Serial2 }).ToArrayAsync(token);
        await serials.LockAsync(keys.SelectMany(row => row.Serial2 is null ? [row.Serial1] : new[] { row.Serial1, row.Serial2 }), token);
        await stockLocks.LockAsync(source.Lines.Select(row => row.VariantId).Distinct().SelectMany(variant => new[]
        {
            StockLockTarget.Goods(variant, branchKey), StockLockTarget.Storage(variant, branchKey),
            StockLockTarget.BranchCost(variant, branchKey), StockLockTarget.Damaged(variant, branchKey),
            StockLockTarget.CompanyCost(variant),
        }), token);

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

        var restored = await RestoreAsync(source, lines, issued, unitIds, reason.Trim(), token);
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

        decimal refund = Math.Max(0m, parcel.PaidAtDispatch - charge);
        payments.AddDue(order, entry, refund, WebRefundDueReason.OrderClosed);
        await db.SaveChangesAsync(token);
        return Result<ClosedWebShipment>.Success(new(SaleShipment.FromOrder(parcel), refund, Math.Max(0m, charge - parcel.PaidAtDispatch)));
    }

    private async Task<Result> RestoreAsync(WebFulfillment source, ShipmentReturnLine[] inspected,
        Dictionary<long, WebFulfillmentLine> issued, long[] unitIds, string reason, CancellationToken token)
    {
        var units = await db.ProductUnits.IgnoreQueryFilters().Where(row => row.BranchId == source.BranchId && unitIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.Id, token);
        var seen = new HashSet<long>();
        var movements = new List<(StockLocation Location, StockLine Line, string? Notes)>();
        foreach (var line in inspected)
        {
            var original = issued[line.PriceLineId!.Value];
            bool damaged = line.Disposition == SaleReturnDisposition.Damaged;
            var location = damaged ? StockLocation.Damaged : StockLocation.Goods;
            if (line.Quantity <= 0 || !Enum.IsDefined(line.Disposition) ||
                line.ProductUnitIds.Length != (original.SerialTracked ? line.Quantity : 0))
                return Result.Failure(Unavailable);

            if (!original.SerialTracked)
            {
                movements.Add((location, new StockLine(original.VariantId, line.Quantity,
                    original.CostUnknown ? null : original.TotalCost / original.Quantity)
                {
                    SourceLineId = original.PriceLineId, CostUnknown = original.CostUnknown,
                }, line.Notes));
                continue;
            }

            foreach (long unitId in line.ProductUnitIds)
            {
                var snapshot = original.Units.SingleOrDefault(row => row.ProductUnitId == unitId);
                if (snapshot is null || !seen.Add(unitId) || !units.TryGetValue(unitId, out var unit) ||
                    unit.VariantId != original.VariantId || unit.Status != ProductUnitStatus.Sold ||
                    unit.Location != StockLocation.Goods || unit.SaleLineId is not null || unit.SoldAtUtc != source.ExecutedAtUtc ||
                    unit.Serial1 != snapshot.Serial1Snapshot || unit.Serial2 != snapshot.Serial2Snapshot)
                    return Result.Failure(Unavailable);

                movements.Add((location, new StockLine(original.VariantId, 1, snapshot.ActualCost)
                {
                    SourceLineId = original.PriceLineId, Unit = unit,
                }, line.Notes));
            }
        }

        foreach (var group in movements.GroupBy(row => row.Location).OrderBy(group => group.Key))
        {
            var result = await stock.MoveAsync(new StockMoveRequest(source.BranchId, StockMovementType.SaleReturnIn,
                group.Key, group.Select(row => row.Line).ToArray())
            {
                SourceType = DocumentType.WebOrder, SourceId = source.OrderId, Reason = reason,
            }, token);
            if (result.IsFailure) return Result.Failure(result.Error);
            foreach (var row in group)
            {
                if (row.Line.Unit is not { } unit) continue;
                unit.Location = group.Key;
                unit.Status = group.Key == StockLocation.Damaged ? ProductUnitStatus.Defective : ProductUnitStatus.InStock;
                unit.UnitCost = row.Line.UnitCost!.Value;
                unit.ConditionNotes = row.Notes ?? unit.ConditionNotes;
                unit.SoldAtUtc = null;
                unit.WarrantyEndsAtUtc = null;
            }
            await db.SaveChangesAsync(token);
        }
        return Result.Success();
    }
}
