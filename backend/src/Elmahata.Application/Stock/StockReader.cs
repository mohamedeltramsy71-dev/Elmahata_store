using Elmahata.Application.Abstractions;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// Reads quantities, the ledger and its totals. Stock tables are filtered by branch, and the
/// branch is settled first by <see cref="StockBranchResolver"/>, so these reads skip that filter.
/// </summary>
public sealed class StockReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly CatalogAccess _access;

    public StockReader(IAppDbContext context, StockBranchResolver branches, CatalogAccess access)
    {
        _context = context;
        _branches = branches;
        _access = access;
    }

    public Task<Result<PagedResult<StockListItem>>> ListAsync(
        StockListQuery query,
        CancellationToken cancellationToken = default) =>
        ReadListAsync(query, query.LowOnly, cancellationToken);

    public Task<Result<PagedResult<StockListItem>>> ListLowAsync(
        StockListQuery query,
        CancellationToken cancellationToken = default) =>
        ReadListAsync(query, lowOnly: true, cancellationToken);

    public async Task<Result<PagedResult<MovementItem>>> MovementsAsync(
        MovementListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var branch = await _branches.ResolveAsync(query.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<PagedResult<MovementItem>>.Failure(branch.Error);
        }

        var movements = Filter(branch.Value, query.VariantId, query.Type, query.Location, query.From, query.To);
        var totalCount = await movements.CountAsync(cancellationToken);
        var page = await movements
            .OrderByDescending(movement => movement.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var variantIds = page.Select(movement => movement.VariantId).Distinct().ToList();
        var names = await _context.ProductVariants
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(variant => variantIds.Contains(variant.Id))
            .ToDictionaryAsync(variant => variant.Id, variant => variant.DisplayName, cancellationToken);
        var withCost = await _access.HasAsync(ProductReader.ViewCostPermission, cancellationToken);

        var items = page
            .Select(movement => new MovementItem(
                movement.Id,
                movement.VariantId,
                names.GetValueOrDefault(movement.VariantId, string.Empty),
                movement.Location,
                movement.Type,
                movement.QuantityChange,
                movement.QuantityAfter,
                withCost ? movement.UnitCost : null,
                withCost && movement.CostUnknown,
                movement.IsNegativeOverride,
                movement.SourceType,
                movement.SourceId,
                movement.TransferGroupId,
                movement.Reason,
                movement.CreatedAtUtc,
                movement.CreatedById))
            .ToList();

        return Result<PagedResult<MovementItem>>.Success(
            new PagedResult<MovementItem>(items, query.Page, query.PageSize, totalCount));
    }

    public async Task<Result<IReadOnlyList<MovementSummaryItem>>> SummaryAsync(
        MovementSummaryQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var branch = await _branches.ResolveAsync(query.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<IReadOnlyList<MovementSummaryItem>>.Failure(branch.Error);
        }

        var rows = await Filter(branch.Value, query.VariantId, type: null, location: null, query.From, query.To)
            .GroupBy(movement => movement.Type)
            .Select(group => new
            {
                Type = group.Key,
                Count = group.Count(),
                QuantityIn = group.Sum(movement => movement.QuantityChange > 0 ? movement.QuantityChange : 0),
                QuantityOut = group.Sum(movement => movement.QuantityChange < 0 ? -movement.QuantityChange : 0),
                NetValue = group.Sum(movement => movement.QuantityChange * movement.UnitCost),
            })
            .ToListAsync(cancellationToken);
        var withCost = await _access.HasAsync(ProductReader.ViewCostPermission, cancellationToken);

        IReadOnlyList<MovementSummaryItem> items = rows
            .OrderBy(row => row.Type)
            .Select(row => new MovementSummaryItem(
                row.Type,
                row.Count,
                row.QuantityIn,
                row.QuantityOut,
                withCost ? row.NetValue : null))
            .ToList();

        return Result<IReadOnlyList<MovementSummaryItem>>.Success(items);
    }

    private IQueryable<StockMovement> Filter(
        int branchId,
        int? variantId,
        StockMovementType? type,
        StockLocation? location,
        DateTime? from,
        DateTime? to)
    {
        var movements = _context.StockMovements
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(movement => movement.BranchId == branchId);

        if (variantId is { } variant)
        {
            movements = movements.Where(movement => movement.VariantId == variant);
        }

        if (type is { } kind)
        {
            movements = movements.Where(movement => movement.Type == kind);
        }

        if (location is { } place)
        {
            movements = movements.Where(movement => movement.Location == place);
        }

        if (from is { } start)
        {
            movements = movements.Where(movement => movement.CreatedAtUtc >= start);
        }

        if (to is { } end)
        {
            movements = movements.Where(movement => movement.CreatedAtUtc <= end);
        }

        return movements;
    }

    private async Task<Result<PagedResult<StockListItem>>> ReadListAsync(
        StockListQuery query,
        bool lowOnly,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var branch = await _branches.ResolveAsync(query.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<PagedResult<StockListItem>>.Failure(branch.Error);
        }

        var branchId = branch.Value;

        // Variants that have ever been stocked in the branch.
        var variants = _context.ProductVariants
            .AsNoTracking()
            .Where(variant =>
                _context.StockLevels.IgnoreQueryFilters()
                    .Any(level => level.VariantId == variant.Id && level.BranchId == branchId)
                || _context.StorageLevels.IgnoreQueryFilters()
                    .Any(level => level.VariantId == variant.Id && level.BranchId == branchId));

        foreach (var word in SearchNormalizer.Normalize(query.Q ?? string.Empty)
            .Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var part = word;
            variants = variants.Where(variant => variant.SearchText.Contains(part));
        }

        if (query.CategoryId is { } categoryId)
        {
            variants = variants.Where(variant => _context.Products
                .Any(product => product.Id == variant.ProductId && product.CategoryId == categoryId));
        }

        if (lowOnly)
        {
            variants = variants.Where(variant => variant.ReorderLevel > 0
                && _context.StockLevels.IgnoreQueryFilters()
                    .Where(level => level.VariantId == variant.Id && level.BranchId == branchId)
                    .Select(level => level.Quantity)
                    .FirstOrDefault() <= variant.ReorderLevel);
        }

        var totalCount = await variants.CountAsync(cancellationToken);
        var ids = await variants
            .OrderBy(variant => variant.DisplayName)
            .ThenBy(variant => variant.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(variant => variant.Id)
            .ToListAsync(cancellationToken);

        return Result<PagedResult<StockListItem>>.Success(new PagedResult<StockListItem>(
            await ItemsAsync(branchId, ids, cancellationToken),
            query.Page,
            query.PageSize,
            totalCount));
    }

    // Keeps the order of the ids.
    private async Task<List<StockListItem>> ItemsAsync(
        int branchId,
        List<int> ids,
        CancellationToken cancellationToken)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var variants = await _context.ProductVariants
            .AsNoTracking()
            .Where(variant => ids.Contains(variant.Id))
            .ToDictionaryAsync(variant => variant.Id, cancellationToken);
        var productIds = variants.Values.Select(variant => variant.ProductId).Distinct().ToList();
        var products = await _context.Products
            .AsNoTracking()
            .Where(product => productIds.Contains(product.Id))
            .ToDictionaryAsync(product => product.Id, cancellationToken);
        var goods = await _context.StockLevels
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(level => level.BranchId == branchId && ids.Contains(level.VariantId))
            .ToDictionaryAsync(level => level.VariantId, cancellationToken);
        var storage = await _context.StorageLevels
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(level => level.BranchId == branchId && ids.Contains(level.VariantId))
            .ToDictionaryAsync(level => level.VariantId, level => level.Quantity, cancellationToken);
        var primaries = await _context.ProductCodes
            .AsNoTracking()
            .Where(code => ids.Contains(code.VariantId) && code.IsPrimary && code.IsActive)
            .ToDictionaryAsync(code => code.VariantId, code => code.Code, cancellationToken);

        var withCost = await _access.HasAsync(ProductReader.ViewCostPermission, cancellationToken);
        var branchCosts = new Dictionary<int, decimal>();
        var companyCosts = new Dictionary<int, decimal>();

        if (withCost)
        {
            branchCosts = await _context.VariantBranchCosts
                .AsNoTracking()
                .IgnoreQueryFilters()
                .Where(cost => cost.BranchId == branchId && ids.Contains(cost.VariantId))
                .ToDictionaryAsync(cost => cost.VariantId, cost => cost.AverageCost, cancellationToken);
            companyCosts = await _context.VariantCosts
                .AsNoTracking()
                .Where(cost => ids.Contains(cost.VariantId))
                .ToDictionaryAsync(cost => cost.VariantId, cost => cost.AverageCost, cancellationToken);
        }

        return ids
            .Where(id => variants.ContainsKey(id) && products.ContainsKey(variants[id].ProductId))
            .Select(id =>
            {
                var variant = variants[id];
                var product = products[variant.ProductId];
                var quantity = goods.TryGetValue(id, out var level) ? level.Quantity : 0;
                var reserved = level?.ReservedQuantity ?? 0;

                return new StockListItem(
                    id,
                    product.Id,
                    product.Name,
                    variant.DisplayName,
                    primaries.GetValueOrDefault(id),
                    variant.ReorderLevel,
                    quantity,
                    reserved,
                    quantity - reserved,
                    storage.GetValueOrDefault(id),
                    variant.ReorderLevel > 0 && quantity <= variant.ReorderLevel,
                    branchCosts.TryGetValue(id, out var average) ? average : null,
                    companyCosts.TryGetValue(id, out var company) ? company : null);
            })
            .ToList();
    }
}
