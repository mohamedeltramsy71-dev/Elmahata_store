using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Purchasing;

/// <summary>Reads purchase returns scoped to the caller's accessible branch(es).</summary>
public sealed class PurchaseReturnReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly ICurrentUser _currentUser;

    public PurchaseReturnReader(
        IAppDbContext context,
        StockBranchResolver branches,
        ICurrentUser currentUser)
    {
        _context = context;
        _branches = branches;
        _currentUser = currentUser;
    }

    public async Task<Result<PagedResult<PurchaseReturnSummary>>> ListAsync(
        PurchaseReturnListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        int? filterBranchId = null;
        if (query.BranchId.HasValue || !_currentUser.HasAllBranchAccess)
        {
            var resolved = await _branches.ResolveAsync(query.BranchId, cancellationToken);
            if (resolved.IsFailure)
            {
                return Result<PagedResult<PurchaseReturnSummary>>.Failure(resolved.Error);
            }

            filterBranchId = resolved.Value;
        }

        var returns = _context.PurchaseReturns.AsNoTracking();

        if (filterBranchId.HasValue)
        {
            returns = returns.Where(item => item.BranchId == filterBranchId.Value);
        }

        if (query.SupplierId.HasValue)
        {
            returns = returns.Where(item => item.SupplierId == query.SupplierId.Value);
        }

        if (query.PurchaseInvoiceId.HasValue)
        {
            returns = returns.Where(item => item.PurchaseInvoiceId == query.PurchaseInvoiceId.Value);
        }

        if (query.FromUtc.HasValue)
        {
            returns = returns.Where(item => item.ReturnDateUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            returns = returns.Where(item => item.ReturnDateUtc <= query.ToUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            returns = returns.Where(item =>
                item.Number.Contains(search)
                || item.PurchaseInvoice.Number.Contains(search)
                || item.Supplier.Name.Contains(search));
        }

        var totalCount = await returns.CountAsync(cancellationToken);
        var items = await returns
            .OrderByDescending(item => item.ReturnDateUtc)
            .ThenByDescending(item => item.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(item => new PurchaseReturnSummary(
                item.Id,
                item.Number,
                item.BranchId,
                item.Branch.Name,
                item.PurchaseInvoiceId,
                item.PurchaseInvoice.Number,
                item.SupplierId,
                item.Supplier.Name,
                item.ReturnDateUtc,
                item.Total,
                item.RefundPaymentId,
                item.Reason,
                item.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<PurchaseReturnSummary>>.Success(
            new PagedResult<PurchaseReturnSummary>(items, query.Page, query.PageSize, totalCount));
    }

    public async Task<Result<PurchaseReturnDetails>> GetAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        var item = await _context.PurchaseReturns
            .AsNoTracking()
            .Where(ret => ret.Id == id)
            .Select(ret => new PurchaseReturnDetails(
                ret.Id,
                ret.Number,
                ret.BranchId,
                ret.Branch.Name,
                ret.PurchaseInvoiceId,
                ret.PurchaseInvoice.Number,
                ret.SupplierId,
                ret.Supplier.Name,
                ret.ReturnDateUtc,
                ret.Total,
                ret.Reason,
                ret.RefundPaymentId,
                ret.RefundPayment != null ? ret.RefundPayment.Amount : 0m,
                ret.CreatedAtUtc,
                ret.Lines
                    .OrderBy(line => line.Id)
                    .Select(line => new PurchaseReturnLineDetails(
                        line.Id,
                        line.PurchaseInvoiceLineId,
                        line.VariantId,
                        line.Variant.DisplayName,
                        line.Location,
                        line.Quantity,
                        line.UnitCost,
                        line.LineTotal,
                        line.Units
                            .OrderBy(u => u.ProductUnitId)
                            .Select(u => new PurchaseReturnUnitItem(
                                u.ProductUnitId,
                                u.ProductUnit.Serial1,
                                u.ProductUnit.Serial2))
                            .ToList()))
                    .ToList()))
            .SingleOrDefaultAsync(cancellationToken);

        return item is null
            ? Result<PurchaseReturnDetails>.Failure(PurchaseReturnErrors.NotFound)
            : Result<PurchaseReturnDetails>.Success(item);
    }
}