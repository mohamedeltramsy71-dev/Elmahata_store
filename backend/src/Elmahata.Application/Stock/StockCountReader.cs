using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>Reads the counting sessions of the branch the user works in.</summary>
public sealed class StockCountReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;

    public StockCountReader(IAppDbContext context, StockBranchResolver branches)
    {
        _context = context;
        _branches = branches;
    }

    public async Task<Result<PagedResult<StockCountListItem>>> ListAsync(
        StockCountListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var branch = await _branches.ResolveAsync(query.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<PagedResult<StockCountListItem>>.Failure(branch.Error);
        }

        var counts = _context.StockCounts
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(count => count.BranchId == branch.Value);

        if (query.Status is { } status)
        {
            counts = counts.Where(count => count.Status == status);
        }

        if (query.Location is { } location)
        {
            counts = counts.Where(count => count.Location == location);
        }

        var total = await counts.CountAsync(cancellationToken);
        var page = await counts
            .OrderByDescending(count => count.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var ids = page.Select(count => count.Id).ToList();
        var lineCounts = await _context.StockCountLines
            .IgnoreQueryFilters()
            .Where(line => ids.Contains(line.StockCountId))
            .GroupBy(line => line.StockCountId)
            .Select(group => new { Id = group.Key, Count = group.Count() })
            .ToDictionaryAsync(row => row.Id, row => row.Count, cancellationToken);
        var items = page
            .Select(count => ToItem(count, lineCounts.GetValueOrDefault(count.Id)))
            .ToList();

        return Result<PagedResult<StockCountListItem>>.Success(
            new PagedResult<StockCountListItem>(items, query.Page, query.PageSize, total));
    }

    public async Task<Result<StockCountDetails>> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        // The branch filter of the count hides the counts of other branches.
        var count = await _context.StockCounts
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (count is null)
        {
            return Result<StockCountDetails>.Failure(StockCountErrors.NotFound);
        }

        var lines = await Project(_context.StockCountLines
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(line => line.StockCountId == id)
                .OrderBy(line => line.Variant.DisplayName)
                .ThenBy(line => line.Id))
            .ToListAsync(cancellationToken);

        return Result<StockCountDetails>.Success(new StockCountDetails(ToItem(count, lines.Count), lines));
    }

    internal static IQueryable<StockCountLineItem> Project(IQueryable<StockCountLine> lines) =>
        lines.Select(line => new StockCountLineItem(
            line.Id,
            line.VariantId,
            line.Variant.DisplayName,
            line.Variant.Product.IsSerialTracked,
            line.SystemQuantity,
            line.CountedQuantity,
            line.CountedQuantity == null ? null : line.CountedQuantity - line.SystemQuantity,
            line.CountedAtUtc,
            line.CountedById,
            line.Reason,
            line.Units.Count));

    internal static StockCountListItem ToItem(StockCount count, int lineCount) =>
        new(
            count.Id,
            count.BranchId,
            count.Number,
            count.Location,
            count.Scope,
            count.CategoryId,
            count.Status,
            lineCount,
            count.StartedAtUtc,
            count.StartedById,
            count.PostedAtUtc,
            count.PostedById,
            count.Notes);
}
