using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

/// <summary>Locks shipment sources before shipment rows. Batches take invoices first, then web orders, each ordered by ID.</summary>
public sealed class ShippingOrderLocks(IAppDbContext db, ISaleInvoiceLock invoices, IShippingRowLocks shipping)
{
    private static readonly Error NotFound = Error.NotFound("الشحنة غير موجودة.", "shipping_order_not_found");

    internal async Task<Result<ShippingOrder>> AcquireAsync(int branchId, long id, CancellationToken token)
    {
        var source = await db.ShippingOrders.AsNoTracking()
            .Where(order => order.BranchId == branchId && order.Id == id)
            .Select(order => new { order.SaleInvoiceId }).SingleOrDefaultAsync(token);
        if (source is null)
        {
            return Result<ShippingOrder>.Failure(NotFound);
        }

        await LockSourcesAsync(branchId, null, [id], token);
        if (source.SaleInvoiceId is long invoiceId)
        {
            if (!await db.SaleInvoices.AnyAsync(invoice => invoice.Id == invoiceId &&
                invoice.BranchId == branchId && invoice.Status == SaleInvoiceStatus.Posted, token))
            {
                return Result<ShippingOrder>.Failure(Error.Conflict(
                    "الفاتورة المرتبطة بالشحنة ليست معتمدة.", "shipping_source_unavailable"));
            }
        }

        await shipping.OrdersAsync(branchId, [id], token);
        var order = await db.ShippingOrders.SingleOrDefaultAsync(row => row.BranchId == branchId && row.Id == id, token);
        return order is null ? Result<ShippingOrder>.Failure(NotFound) : Result<ShippingOrder>.Success(order);
    }

    internal async Task LockSourcesAsync(int branch, int? company, long[] shipmentIds, CancellationToken token)
    {
        var shipments = db.ShippingOrders.AsNoTracking().Where(row => row.BranchId == branch &&
            (company == null || row.CompanyId == company) && shipmentIds.Contains(row.Id));
        var invoiceIds = await shipments.Where(row => row.SaleInvoiceId != null)
            .Select(row => row.SaleInvoiceId!.Value).Distinct().OrderBy(id => id).ToArrayAsync(token);
        foreach (var id in invoiceIds)
        {
            await invoices.AcquireAsync(id, branch, token);
        }

        // Legacy web shipments remain readable without inventing a fulfillment or order link.
        var linkedOrders = await (from shipment in shipments
                                  join fulfillment in db.WebFulfillments.AsNoTracking() on shipment.Id equals fulfillment.ShippingOrderId
                                  where shipment.SourceKind == ShippingSourceKind.Web && fulfillment.BranchId == branch
                                  select fulfillment.OrderId).Distinct().ToArrayAsync(token);
        await shipping.WebOrdersAsync(branch, linkedOrders, token);
    }

    internal async Task RecordWebEventAsync(ShippingOrder shipment, ShippingEvent evidence, CancellationToken token)
    {
        if (shipment.SourceKind != ShippingSourceKind.Web) return;
        var order = await (from fulfillment in db.WebFulfillments.AsNoTracking()
                           join webOrder in db.WebOrders.AsNoTracking() on fulfillment.OrderId equals webOrder.Id
                           where fulfillment.BranchId == shipment.BranchId && webOrder.BranchId == shipment.BranchId &&
                               fulfillment.ShippingOrderId == shipment.Id
                           select new { webOrder.Id, webOrder.Status, fulfillment.AttemptId }).SingleOrDefaultAsync(token);
        if (order is null) return;

        db.WebOrderEvents.Add(new WebOrderEvent
        {
            BranchId = shipment.BranchId, OrderId = order.Id, AttemptId = order.AttemptId,
            EventKey = $"shipping-event:{evidence.Id}", Kind = $"Shipping{evidence.EventType}",
            FromStatus = order.Status, ToStatus = order.Status, ActorKind = WebOrderActorKind.Staff,
            StaffId = evidence.ActorId, OccurredAtUtc = evidence.OccurredAtUtc, Reason = evidence.Reason,
        });
        await db.SaveChangesAsync(token);
    }
}
