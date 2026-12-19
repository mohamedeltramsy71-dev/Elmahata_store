using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

/// <summary>Locks all selected serials and stock rows before serializing changes to the original invoice.</summary>
public sealed class SaleCorrectionLocks
{
    private readonly IAppDbContext _context;
    private readonly ISerialLock _serials;
    private readonly IStockRowLock _stock;
    private readonly ISaleInvoiceLock _invoices;
    private readonly IShippingRowLocks _shipping;

    public SaleCorrectionLocks(IAppDbContext context, ISerialLock serials, IStockRowLock stock, ISaleInvoiceLock invoices, IShippingRowLocks shipping)
    {
        _context = context;
        _serials = serials;
        _stock = stock;
        _invoices = invoices;
        _shipping = shipping;
    }

    internal Task<Result<SaleInvoice>> AcquireAsync(
        long id, int branchId, IReadOnlyList<PostSaleLineRequest> replacements, CancellationToken cancellationToken) =>
        AcquireCoreAsync(id, branchId, replacements, null, cancellationToken);

    internal Task<Result<SaleInvoice>> AcquireShipmentAsync(long id, int branchId, long shipmentId, CancellationToken token) =>
        AcquireCoreAsync(id, branchId, [], shipmentId, token);

    private async Task<Result<SaleInvoice>> AcquireCoreAsync(
        long id, int branchId, IReadOnlyList<PostSaleLineRequest> replacements, long? expectedShipmentId, CancellationToken cancellationToken)
    {
        var original = await ReadAsync(id, branchId, tracked: false, cancellationToken);
        if (original is null)
        {
            return Result<SaleInvoice>.Failure(Error.NotFound("الفاتورة الأصلية غير موجودة في الفرع."));
        }

        // Cover the complete original invoice, including cancellation, with the same lock set.
        // Use current serial keys when available, and take all replacement keys in the same pass.
        long[] units = [.. original.Lines.SelectMany(line => line.Units).Select(unit => unit.ProductUnitId)
            .Concat(replacements.SelectMany(line => line.ProductUnitIds ?? []))
            .Distinct()];
        if (units.Length > 0)
        {
            var keys = await _context.ProductUnits.AsNoTracking()
                .Where(unit => unit.BranchId == branchId && units.Contains(unit.Id))
                .Select(unit => new { unit.Serial1, unit.Serial2 }).ToListAsync(cancellationToken);
            await _serials.LockAsync(keys.SelectMany(unit => unit.Serial2 is null
                ? new[] { unit.Serial1 }
                : new[] { unit.Serial1, unit.Serial2 }), cancellationToken);
        }

        int[] variants = [.. original.Lines.Select(line => line.VariantId)
            .Concat(replacements.Select(line => line.VariantId)).Distinct()];
        await _stock.LockAsync(variants.SelectMany(variant => new[]
        {
            StockLockTarget.Goods(variant, branchId),
            StockLockTarget.Storage(variant, branchId),
            StockLockTarget.BranchCost(variant, branchId),
            StockLockTarget.Damaged(variant, branchId),
            StockLockTarget.CompanyCost(variant),
        }), cancellationToken);
        await _invoices.AcquireAsync(id, branchId, cancellationToken);

        var invoice = await ReadAsync(id, branchId, tracked: true, cancellationToken);
        var shipmentId = await _context.ShippingOrders.AsNoTracking()
            .Where(order => order.BranchId == branchId && order.SaleInvoiceId == id)
            .Select(order => (long?)order.Id).SingleOrDefaultAsync(cancellationToken);
        if (shipmentId is long orderId)
        {
            await _shipping.OrdersAsync(branchId, [orderId], cancellationToken);
        }

        if (shipmentId != expectedShipmentId)
        {
            return Result<SaleInvoice>.Failure(Error.Conflict(
                "هذه الفاتورة مرتبطة بشحنة. استخدم إجراءات الشحنة لتصحيحها.", "sale_shipping_correction_required"));
        }

        return invoice is { Status: SaleInvoiceStatus.Posted }
            ? Result<SaleInvoice>.Success(invoice)
            : Result<SaleInvoice>.Failure(Error.Conflict("الفاتورة الأصلية ملغاة أو غير متاحة.", "sale_correction_unavailable"));
    }

    private Task<SaleInvoice?> ReadAsync(long id, int branchId, bool tracked, CancellationToken cancellationToken)
    {
        var query = tracked ? _context.SaleInvoices : _context.SaleInvoices.AsNoTracking();
        return query.Include(invoice => invoice.Lines).ThenInclude(line => line.Units)
            .SingleOrDefaultAsync(invoice => invoice.Id == id && invoice.BranchId == branchId, cancellationToken);
    }
}
