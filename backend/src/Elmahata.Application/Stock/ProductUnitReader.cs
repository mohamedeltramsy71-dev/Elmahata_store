using Elmahata.Application.Abstractions;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// Reads pieces by their numbers. The pieces are filtered by branch, and the branch is settled
/// first here, so these reads skip that filter.
/// </summary>
public sealed class ProductUnitReader
{
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly CatalogAccess _access;
    private readonly ICurrentUser _currentUser;

    public ProductUnitReader(
        IAppDbContext context,
        StockBranchResolver branches,
        CatalogAccess access,
        ICurrentUser currentUser)
    {
        _context = context;
        _branches = branches;
        _access = access;
        _currentUser = currentUser;
    }

    public async Task<Result<PagedResult<ProductUnitItem>>> ListAsync(
        UnitListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var branch = await _branches.ResolveAsync(query.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<PagedResult<ProductUnitItem>>.Failure(branch.Error);
        }

        var branchId = branch.Value;
        var units = _context.ProductUnits
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(unit => unit.BranchId == branchId);

        if (query.VariantId is { } variant)
        {
            units = units.Where(unit => unit.VariantId == variant);
        }

        if (query.Status is { } status)
        {
            units = units.Where(unit => unit.Status == status);
        }

        if (query.Location is { } location)
        {
            units = units.Where(unit => unit.Location == location);
        }

        if (!string.IsNullOrWhiteSpace(query.Q))
        {
            var part = SerialNumber.Normalize(query.Q);
            units = units.Where(unit => unit.Serial1.Contains(part)
                || (unit.Serial2 != null && unit.Serial2.Contains(part)));
        }

        var totalCount = await units.CountAsync(cancellationToken);
        var page = await units
            .OrderByDescending(unit => unit.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .ToListAsync(cancellationToken);
        var items = await ToItemsAsync(page, cancellationToken);

        return Result<PagedResult<ProductUnitItem>>.Success(
            new PagedResult<ProductUnitItem>(items, query.Page, query.PageSize, totalCount));
    }

    public async Task<Result<ProductUnitItem>> GetAsync(long id, CancellationToken cancellationToken = default)
    {
        var unit = await _context.ProductUnits
            .AsNoTracking()
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        // A piece of another branch is not shown to someone who works in one branch only.
        if (unit is null || !CanSee(unit))
        {
            return Result<ProductUnitItem>.Failure(ProductUnitErrors.UnitNotFound);
        }

        return Result<ProductUnitItem>.Success((await ToItemsAsync([unit], cancellationToken)).Single());
    }

    public async Task<Result<UnitLookupResult>> LookupAsync(
        UnitLookupQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var serial = SerialNumber.Normalize(query.Serial ?? string.Empty);

        if (string.IsNullOrWhiteSpace(serial))
        {
            return Result<UnitLookupResult>.Failure(ProductUnitErrors.SerialRequired);
        }

        var units = await _context.ProductUnits
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(item => item.Serial1 == serial || item.Serial2 == serial)
            .ToListAsync(cancellationToken);

        // The two numbers are unique across both columns, so there is one piece at most.
        var unit = units.FirstOrDefault();

        if (unit is null)
        {
            return Result<UnitLookupResult>.Failure(ProductUnitErrors.UnitNotFound);
        }

        if (!CanSee(unit))
        {
            return Result<UnitLookupResult>.Success(new UnitLookupResult(InOtherBranch: true, Unit: null));
        }

        var item = (await ToItemsAsync([unit], cancellationToken)).Single();

        return Result<UnitLookupResult>.Success(new UnitLookupResult(InOtherBranch: false, item));
    }

    private bool CanSee(ProductUnit unit) =>
        _currentUser.HasAllBranchAccess || (_currentUser.BranchId is { } own && own == unit.BranchId);

    private async Task<List<ProductUnitItem>> ToItemsAsync(
        List<ProductUnit> units,
        CancellationToken cancellationToken)
    {
        var variantIds = units.Select(unit => unit.VariantId).Distinct().ToList();
        var names = await _context.ProductVariants
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(variant => variantIds.Contains(variant.Id))
            .ToDictionaryAsync(variant => variant.Id, variant => variant.DisplayName, cancellationToken);
        var withCost = await _access.HasAsync(ProductReader.ViewCostPermission, cancellationToken);

        return units
            .Select(unit => new ProductUnitItem(
                unit.Id,
                unit.VariantId,
                names.GetValueOrDefault(unit.VariantId, string.Empty),
                unit.BranchId,
                unit.Location,
                unit.Serial1,
                unit.Serial2,
                unit.Condition,
                unit.Status,
                withCost ? unit.UnitCost : null,
                unit.ConditionNotes,
                unit.SoldAtUtc,
                unit.WarrantyEndsAtUtc,
                unit.CreatedAtUtc))
            .ToList();
    }
}
