using Elmahata.Application.Abstractions;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

internal static class WebTradingReport
{
    internal static IQueryable<Shipment> Shipments(IAppDbContext db, int branch) =>
        from fulfillment in db.WebFulfillments.AsNoTracking()
        join parcel in db.ShippingOrders.AsNoTracking() on fulfillment.ShippingOrderId equals parcel.Id
        where fulfillment.BranchId == branch && parcel.BranchId == branch && parcel.SourceKind == ShippingSourceKind.Web
        select new Shipment { FulfillmentId = fulfillment.Id, OrderId = fulfillment.OrderId, ExecutedAtUtc = fulfillment.ExecutedAtUtc, Parcel = parcel };

    internal static async Task<WebTradingActivity> ReadAsync(IAppDbContext db, int branch, UtcRange range, CancellationToken token)
    {
        var parcels = Shipments(db, branch);
        var delivered = parcels.Where(row => row.Parcel.DeliveredAtUtc >= range.StartUtc && row.Parcel.DeliveredAtUtc < range.EndUtc);
        var sales = await (from parcel in delivered
                           join line in db.WebFulfillmentLines.AsNoTracking() on parcel.FulfillmentId equals line.FulfillmentId
                           where line.BranchId == branch
                           select line).GroupBy(_ => 1).Select(rows => new WebGoodsActivity(
                               rows.Sum(row => (long)row.Quantity), rows.Sum(row => row.NetAmount),
                               rows.Sum(row => row.CostUnknown ? 0m : row.TotalCost),
                               rows.Sum(row => row.CostUnknown ? (long)row.Quantity : 0L))).SingleOrDefaultAsync(token);

        var returns = db.WebCorrections.AsNoTracking().Where(row => row.BranchId == branch &&
            row.PostedAtUtc >= range.StartUtc && row.PostedAtUtc < range.EndUtc);
        var reversed = await returns.SelectMany(row => row.Lines).GroupBy(_ => 1).Select(rows => new WebGoodsActivity(
            rows.Sum(row => (long)row.Quantity), rows.Sum(row => row.NetRefund),
            rows.Sum(row => row.CostUnknown ? 0m : row.RestoredCost),
            rows.Sum(row => row.CostUnknown ? (long)row.Quantity : 0L))).SingleOrDefaultAsync(token);

        var delivery = await delivered.GroupBy(_ => 1).Select(rows => new
        {
            Fees = rows.Sum(row => row.Parcel.DeliveryFee), Cod = rows.Sum(row => row.Parcel.CodCollected ?? 0m),
        }).SingleOrDefaultAsync(token);
        decimal deliveryRefund = await returns.SumAsync(row => row.DeliveryFeeRefund, token);
        decimal refused = await RecoveredRefusalAsync(db, branch, range, token);
        decimal carrierCosts = await (from entry in db.CarrierEntries.AsNoTracking()
                                      join parcel in parcels on entry.ShippingOrderId equals parcel.Parcel.Id
                                      where entry.BranchId == branch && entry.OccurredAtUtc >= range.StartUtc && entry.OccurredAtUtc < range.EndUtc &&
                                          (entry.Kind == CarrierEntryKind.OutboundFee || entry.Kind == CarrierEntryKind.ReturnFee)
                                      select -entry.SignedAmount).SumAsync(token);
        return new(sales ?? new(0, 0m, 0m, 0), reversed ?? new(0, 0m, 0m, 0),
            delivery?.Fees ?? 0m, deliveryRefund, refused, carrierCosts, delivery?.Cod ?? 0m);
    }

    internal static async Task<decimal> RecoveredRefusalAsync(IAppDbContext db, int branch, UtcRange range, CancellationToken token)
    {
        var balances = db.WebRefusalBalances.AsNoTracking().Where(row => row.BranchId == branch);
        var events = db.WebOrderEvents.AsNoTracking().Where(row => row.BranchId == branch &&
            row.OccurredAtUtc >= range.StartUtc && row.OccurredAtUtc < range.EndUtc);
        var advance = from balance in balances
                      join evidence in events on balance.ClosureEventId equals evidence.Id
                      select balance.AppliedFromPrepayment;
        var late = from balance in balances
                   join evidence in events on balance.ResolutionEventId equals evidence.Id
                   select balance.AppliedFromLateReceipt;
        return await advance.Concat(late).SumAsync(token);
    }

    internal sealed class Shipment
    {
        public long FulfillmentId { get; init; }
        public long OrderId { get; init; }
        public DateTime ExecutedAtUtc { get; init; }
        public ShippingOrder Parcel { get; init; } = null!;
    }
}
