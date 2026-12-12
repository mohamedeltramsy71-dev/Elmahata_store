using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

internal sealed record SaleShelf(int Quantity, int Reserved, decimal? AverageCost);
internal sealed record LockedSaleStock(
    IReadOnlyDictionary<int, SaleShelf> Shelves,
    IReadOnlyDictionary<long, ProductUnit> Units);

/// <summary>Locks the keys shared with serial moves and stock writes, then reads the sale's snapshots.</summary>
public sealed class SaleStockReader
{
    private const int MaxUnits = 1_000;

    private static readonly Error InvalidUnits = Error.Conflict(
        "راجع الأجهزة المختارة. الجهاز لازم يكون متاحًا في بضاعة الفرع ومطابقًا للصنف.", "sale_units_unavailable");

    private readonly IAppDbContext _context;
    private readonly ISerialLock _serialLock;
    private readonly IStockRowLock _stockLock;

    public SaleStockReader(IAppDbContext context, ISerialLock serialLock, IStockRowLock stockLock)
    {
        _context = context;
        _serialLock = serialLock;
        _stockLock = stockLock;
    }

    internal async Task<Result<LockedSaleStock>> LockAsync(
        int branchId, IReadOnlyList<PostSaleLineRequest> lines, CancellationToken cancellationToken)
    {
        var ids = new Dictionary<long, int>();
        foreach (var line in lines)
        {
            if (line.ProductUnitIds is not { Count: > 0 } units)
            {
                continue;
            }

            if (units.Count != line.Quantity || units.Count > MaxUnits - ids.Count)
            {
                return Result<LockedSaleStock>.Failure(InvalidUnits);
            }

            foreach (long id in units)
            {
                if (id <= 0 || !ids.TryAdd(id, line.VariantId))
                {
                    return Result<LockedSaleStock>.Failure(InvalidUnits);
                }
            }
        }

        long[] unitIds = [.. ids.Keys];
        if (unitIds.Length > 0)
        {
            var serials = await _context.ProductUnits.AsNoTracking()
                .Where(unit => unit.BranchId == branchId && unitIds.Contains(unit.Id))
                .Select(unit => new { unit.Serial1, unit.Serial2 }).ToListAsync(cancellationToken);
            if (serials.Count != unitIds.Length)
            {
                return Result<LockedSaleStock>.Failure(InvalidUnits);
            }

            // Register and transfer use these same serial locks before stock rows.
            await _serialLock.LockAsync(
                serials.SelectMany(unit => unit.Serial2 is null ? new[] { unit.Serial1 } : new[] { unit.Serial1, unit.Serial2 }),
                cancellationToken);
        }

        int[] variantIds = [.. lines.Select(line => line.VariantId).Distinct()];
        await _stockLock.LockAsync(variantIds.SelectMany(id => new[]
        {
            StockLockTarget.Goods(id, branchId),
            StockLockTarget.Storage(id, branchId),
            StockLockTarget.BranchCost(id, branchId),
        }), cancellationToken);

        var selected = unitIds.Length == 0
            ? new Dictionary<long, ProductUnit>()
            : await _context.ProductUnits.Where(unit => unit.BranchId == branchId && unitIds.Contains(unit.Id)
                && unit.Status == ProductUnitStatus.InStock && unit.Location == StockLocation.Goods)
                .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        if (selected.Count != unitIds.Length || selected.Values.Any(unit => ids[unit.Id] != unit.VariantId))
        {
            return Result<LockedSaleStock>.Failure(InvalidUnits);
        }

        var levels = await _context.StockLevels.AsNoTracking()
            .Where(level => level.BranchId == branchId && variantIds.Contains(level.VariantId))
            .ToDictionaryAsync(level => level.VariantId, cancellationToken);
        var costs = await _context.VariantBranchCosts.AsNoTracking()
            .Where(cost => cost.BranchId == branchId && variantIds.Contains(cost.VariantId))
            .ToDictionaryAsync(cost => cost.VariantId, cost => cost.AverageCost, cancellationToken);

        var shelves = variantIds.ToDictionary(id => id, id =>
        {
            var level = levels.GetValueOrDefault(id);
            return new SaleShelf(level?.Quantity ?? 0, level?.ReservedQuantity ?? 0,
                costs.TryGetValue(id, out decimal cost) ? cost : null);
        });

        return Result<LockedSaleStock>.Success(new(shelves, selected));
    }
}
