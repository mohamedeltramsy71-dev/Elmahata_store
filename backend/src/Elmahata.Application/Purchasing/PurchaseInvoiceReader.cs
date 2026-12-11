using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Purchasing;

/// <summary>Reads purchase invoices scoped to the caller's accessible branch(es).</summary>
public sealed class PurchaseInvoiceReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly ICurrentUser _currentUser;

    public PurchaseInvoiceReader(
        IAppDbContext context,
        StockBranchResolver branches,
        ICurrentUser currentUser)
    {
        _context = context;
        _branches = branches;
        _currentUser = currentUser;
    }

    public async Task<Result<PagedResult<PurchaseInvoiceSummary>>> ListAsync(
        PurchaseInvoiceListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        int? filterBranchId = null;
        if (query.BranchId.HasValue || !_currentUser.HasAllBranchAccess)
        {
            var resolved = await _branches.ResolveAsync(query.BranchId, cancellationToken);
            if (resolved.IsFailure)
            {
                return Result<PagedResult<PurchaseInvoiceSummary>>.Failure(resolved.Error);
            }

            filterBranchId = resolved.Value;
        }

        var invoices = _context.PurchaseInvoices.AsNoTracking();

        if (filterBranchId.HasValue)
        {
            invoices = invoices.Where(invoice => invoice.BranchId == filterBranchId.Value);
        }

        if (query.SupplierId.HasValue)
        {
            invoices = invoices.Where(invoice => invoice.SupplierId == query.SupplierId.Value);
        }

        if (query.Status.HasValue)
        {
            invoices = invoices.Where(invoice => invoice.Status == query.Status.Value);
        }

        if (query.FromUtc.HasValue)
        {
            invoices = invoices.Where(invoice => invoice.InvoiceDateUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            invoices = invoices.Where(invoice => invoice.InvoiceDateUtc <= query.ToUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            invoices = invoices.Where(invoice =>
                invoice.Number.Contains(search)
                || (invoice.SupplierInvoiceNo != null && invoice.SupplierInvoiceNo.Contains(search))
                || invoice.Supplier.Name.Contains(search));
        }

        var totalCount = await invoices.CountAsync(cancellationToken);
        var items = await invoices
            .OrderByDescending(invoice => invoice.InvoiceDateUtc)
            .ThenByDescending(invoice => invoice.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(invoice => new PurchaseInvoiceSummary(
                invoice.Id,
                invoice.Number,
                invoice.BranchId,
                invoice.Branch.Name,
                invoice.SupplierId,
                invoice.Supplier.Name,
                invoice.SupplierInvoiceNo,
                invoice.InvoiceDateUtc,
                invoice.Total,
                invoice.PaidAtCreation,
                invoice.Status,
                invoice.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<PurchaseInvoiceSummary>>.Success(
            new PagedResult<PurchaseInvoiceSummary>(items, query.Page, query.PageSize, totalCount));
    }

    public async Task<Result<PurchaseInvoiceDetails>> GetAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        var invoice = await _context.PurchaseInvoices
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new PurchaseInvoiceDetails(
                item.Id,
                item.Number,
                item.BranchId,
                item.Branch.Name,
                item.SupplierId,
                item.Supplier.Name,
                item.SupplierInvoiceNo,
                item.InvoiceDateUtc,
                item.Total,
                item.PaidAtCreation,
                item.PaymentMethodId,
                item.PaymentMethod != null ? item.PaymentMethod.Name : null,
                item.SupplierPaymentId,
                item.Status,
                item.CancelledAtUtc,
                item.CancelReason,
                item.Notes,
                item.CreatedAtUtc,
                item.Lines
                    .OrderBy(line => line.Id)
                    .Select(line => new PurchaseInvoiceLineDetails(
                        line.Id,
                        line.VariantId,
                        line.Variant.DisplayName,
                        line.Location,
                        line.Quantity,
                        line.UnitCost,
                        line.LineTotal,
                        line.ReturnedQuantity,
                        line.AppliedSalePrice,
                        line.AppliedMinSalePrice,
                        line.Notes))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

        return invoice is null
            ? Result<PurchaseInvoiceDetails>.Failure(PurchaseInvoiceErrors.NotFound)
            : Result<PurchaseInvoiceDetails>.Success(invoice);
    }
}