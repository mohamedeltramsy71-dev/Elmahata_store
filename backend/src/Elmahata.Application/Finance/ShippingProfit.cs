using Elmahata.Application.Abstractions;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed record ShippingProfitBreakdown(decimal RecognizedDeliveryFees, decimal RefundedDeliveryFees,
    decimal RefusalCharges, decimal OutboundCosts, decimal ReturnCosts, decimal PendingDeliveryFees)
{
    public decimal NetRevenue => RecognizedDeliveryFees - RefundedDeliveryFees + RefusalCharges;
    public decimal CarrierCosts => OutboundCosts + ReturnCosts;
    public decimal NetImpact => NetRevenue - CarrierCosts;
}

internal static class ShippingProfit
{
    internal static async Task<ShippingProfitBreakdown> ReadAsync(IAppDbContext db, int branchId, int? cashierId,
        UtcRange range, CancellationToken token)
    {
        var invoices = db.SaleInvoices.AsNoTracking().Where(row =>
            row.BranchId == branchId && (cashierId == null || row.PostedById == cashierId));
        var orders = db.ShippingOrders.AsNoTracking().Where(row => row.BranchId == branchId &&
            (cashierId == null || invoices.Any(invoice => invoice.Id == row.SaleInvoiceId)));
        var recognized = await orders.Where(row => row.DeliveredAtUtc >= range.StartUtc && row.DeliveredAtUtc < range.EndUtc)
            .SumAsync(row => row.DeliveryFee, token);

        // A refused parcel never earned its original shipping fee. Its refund reverses the invoice, not shipping revenue.
        var refunded = await (from row in db.SaleReturns.AsNoTracking()
                              join order in orders on row.OriginalInvoiceId equals order.SaleInvoiceId
                              where row.BranchId == branchId && row.PostedAtUtc >= range.StartUtc &&
                                  row.PostedAtUtc < range.EndUtc && order.DeliveredAtUtc <= row.PostedAtUtc
                              select row.DeliveryFeeRefund).SumAsync(token);
        var refusalCharges = await (from row in db.ShippingCustomerEffects.AsNoTracking()
                                    join order in orders on row.ShippingOrderId equals order.Id
                                    where row.BranchId == branchId && row.Kind == ShippingCustomerEffectKind.RefusalCharge &&
                                        row.CreatedAtUtc >= range.StartUtc && row.CreatedAtUtc < range.EndUtc
                                    select row.SignedAmount).SumAsync(token);
        var costs = await (from row in db.CarrierEntries.AsNoTracking()
                           join order in orders on row.ShippingOrderId equals order.Id
                           where row.BranchId == branchId && row.OccurredAtUtc >= range.StartUtc && row.OccurredAtUtc < range.EndUtc &&
                               (row.Kind == CarrierEntryKind.OutboundFee || row.Kind == CarrierEntryKind.ReturnFee)
                           group row by row.Kind into byKind
                           select new { Kind = byKind.Key, Amount = -byKind.Sum(row => row.SignedAmount) })
            .ToDictionaryAsync(row => row.Kind, row => row.Amount, token);
        var pending = await orders.Where(row => row.CreatedAtUtc < range.EndUtc &&
                (row.DeliveredAtUtc == null || row.DeliveredAtUtc >= range.EndUtc) &&
                (row.RefusedAtUtc == null || row.RefusedAtUtc >= range.EndUtc) &&
                !db.ShippingEvents.Any(e => e.BranchId == branchId && e.ShippingOrderId == row.Id &&
                    e.EventType == ShippingEventKind.Cancelled && e.OccurredAtUtc < range.EndUtc))
            .SumAsync(row => row.DeliveryFee, token);

        return new(recognized, refunded, refusalCharges, costs.GetValueOrDefault(CarrierEntryKind.OutboundFee),
            costs.GetValueOrDefault(CarrierEntryKind.ReturnFee), pending);
    }
}
