using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

/// <summary>Locks the source invoice before the shipment, in the same order as a sale correction.</summary>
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

        if (source.SaleInvoiceId is long invoiceId)
        {
            await invoices.AcquireAsync(invoiceId, branchId, token);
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
}
