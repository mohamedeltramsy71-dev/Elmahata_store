using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Suppliers;

/// <summary>Reads branch-scoped supplier statements and ledger entries.</summary>
public sealed class SupplierAccountReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;

    public SupplierAccountReader(IAppDbContext context, StockBranchResolver branches)
    {
        _context = context;
        _branches = branches;
    }

    public async Task<Result<SupplierStatementDetails>> GetStatementAsync(
        int supplierId,
        SupplierStatementQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var branchResult = await _branches.ResolveAsync(query.BranchId, cancellationToken);
        if (branchResult.IsFailure)
        {
            return Result<SupplierStatementDetails>.Failure(branchResult.Error);
        }

        var branchId = branchResult.Value;

        var supplier = await _context.Suppliers
            .AsNoTracking()
            .Where(item => item.Id == supplierId)
            .Select(item => new { item.Id, item.Name })
            .SingleOrDefaultAsync(cancellationToken);

        if (supplier is null)
        {
            return Result<SupplierStatementDetails>.Failure(SupplierErrors.NotFound);
        }

        var branchName = await _context.Branches
            .AsNoTracking()
            .Where(branch => branch.Id == branchId)
            .Select(branch => branch.Name)
            .SingleAsync(cancellationToken);

        var currentBalance = await _context.SupplierBranchBalances
            .AsNoTracking()
            .Where(item => item.SupplierId == supplierId && item.BranchId == branchId)
            .Select(item => (decimal?)item.Balance)
            .SingleOrDefaultAsync(cancellationToken) ?? 0m;

        var baseEntries = _context.SupplierEntries
            .AsNoTracking()
            .Where(entry => entry.SupplierId == supplierId && entry.BranchId == branchId);

        var openingBalance = query.FromUtc.HasValue
            ? await baseEntries
                .Where(entry => entry.CreatedAtUtc < query.FromUtc.Value)
                .SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0m
            : 0m;

        var filtered = baseEntries;

        if (query.FromUtc.HasValue)
        {
            filtered = filtered.Where(entry => entry.CreatedAtUtc >= query.FromUtc.Value);
        }

        if (query.ToUtc.HasValue)
        {
            filtered = filtered.Where(entry => entry.CreatedAtUtc <= query.ToUtc.Value);
        }

        if (query.Type.HasValue)
        {
            filtered = filtered.Where(entry => entry.Type == query.Type.Value);
        }

        var periodAdditions = await filtered
            .Where(entry => entry.Amount > 0m)
            .SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0m;

        var periodReductionsSigned = await filtered
            .Where(entry => entry.Amount < 0m)
            .SumAsync(entry => (decimal?)entry.Amount, cancellationToken) ?? 0m;

        var totalCount = await filtered.CountAsync(cancellationToken);
        var items = await filtered
            .OrderByDescending(entry => entry.CreatedAtUtc)
            .ThenByDescending(entry => entry.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(entry => new SupplierEntryItem(
                entry.Id,
                entry.BranchId,
                entry.Type,
                entry.Amount,
                entry.BalanceAfter,
                entry.SourceType,
                entry.SourceId,
                entry.ReversalOfEntryId,
                entry.Reason,
                entry.CreatedAtUtc,
                entry.CreatedById))
            .ToListAsync(cancellationToken);

        return Result<SupplierStatementDetails>.Success(new SupplierStatementDetails(
            supplier.Id,
            supplier.Name,
            branchId,
            branchName,
            Money.Round2(currentBalance),
            Money.Round2(openingBalance),
            Money.Round2(periodAdditions),
            Money.Round2(-periodReductionsSigned),
            new PagedResult<SupplierEntryItem>(items, query.Page, query.PageSize, totalCount)));
    }
}