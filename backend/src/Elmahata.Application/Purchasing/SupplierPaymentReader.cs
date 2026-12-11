using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Purchasing;

/// <summary>Reads branch-scoped supplier payments.</summary>
public sealed class SupplierPaymentReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly ICurrentUser _currentUser;

    public SupplierPaymentReader(
        IAppDbContext context,
        StockBranchResolver branches,
        ICurrentUser currentUser)
    {
        _context = context;
        _branches = branches;
        _currentUser = currentUser;
    }

    public async Task<Result<PagedResult<SupplierPaymentSummary>>> ListAsync(
        SupplierPaymentListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        int? filterBranchId = null;
        if (query.BranchId.HasValue || !_currentUser.HasAllBranchAccess)
        {
            var resolved = await _branches.ResolveAsync(query.BranchId, cancellationToken);
            if (resolved.IsFailure)
            {
                return Result<PagedResult<SupplierPaymentSummary>>.Failure(resolved.Error);
            }

            filterBranchId = resolved.Value;
        }

        var payments = _context.SupplierPayments.AsNoTracking();

        if (filterBranchId.HasValue)
        {
            payments = payments.Where(item => item.BranchId == filterBranchId.Value);
        }

        if (query.SupplierId.HasValue)
        {
            payments = payments.Where(item => item.SupplierId == query.SupplierId.Value);
        }

        if (query.Direction.HasValue)
        {
            payments = payments.Where(item => item.Direction == query.Direction.Value);
        }

        if (query.Status.HasValue)
        {
            payments = payments.Where(item => item.Status == query.Status.Value);
        }

        if (query.FromUtc.HasValue)
        {
            payments = payments.Where(item => item.PaidAtUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            payments = payments.Where(item => item.PaidAtUtc <= query.ToUtc.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var search = query.Search.Trim();
            payments = payments.Where(item =>
                item.Number.Contains(search)
                || item.Supplier.Name.Contains(search)
                || (item.Reference != null && item.Reference.Contains(search)));
        }

        var totalCount = await payments.CountAsync(cancellationToken);
        var items = await payments
            .OrderByDescending(item => item.PaidAtUtc)
            .ThenByDescending(item => item.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(item => new SupplierPaymentSummary(
                item.Id,
                item.Number,
                item.BranchId,
                item.Branch.Name,
                item.SupplierId,
                item.Supplier.Name,
                item.Direction,
                item.PaymentMethodId,
                item.PaymentMethod.Name,
                item.Amount,
                item.PaidAtUtc,
                item.Status,
                item.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return Result<PagedResult<SupplierPaymentSummary>>.Success(
            new PagedResult<SupplierPaymentSummary>(items, query.Page, query.PageSize, totalCount));
    }

    public async Task<Result<SupplierPaymentDetails>> GetAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        var payment = await _context.SupplierPayments
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new SupplierPaymentDetails(
                item.Id,
                item.Number,
                item.BranchId,
                item.Branch.Name,
                item.SupplierId,
                item.Supplier.Name,
                item.Direction,
                item.PaymentMethodId,
                item.PaymentMethod.Name,
                item.Amount,
                item.PaidAtUtc,
                item.ShiftId,
                item.PurchaseInvoiceId,
                item.PurchaseReturnId,
                item.Reference,
                item.Notes,
                item.Status,
                item.VoidedAtUtc,
                item.VoidReason,
                item.CreatedAtUtc))
            .SingleOrDefaultAsync(cancellationToken);

        return payment is null
            ? Result<SupplierPaymentDetails>.Failure(SupplierPaymentErrors.NotFound)
            : Result<SupplierPaymentDetails>.Success(payment);
    }
}