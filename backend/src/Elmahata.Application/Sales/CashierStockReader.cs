using Elmahata.Application.Abstractions;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

/// <summary>Observes the quantity and serialized pieces currently on the branch's sellable shelf.</summary>
public sealed class CashierStockReader
{
    private readonly IAppDbContext _context;

    public CashierStockReader(IAppDbContext context)
    {
        _context = context;
    }

    internal IQueryable<ProductUnit> SellableUnits(int branchId) => _context.ProductUnits.AsNoTracking().Where(unit =>
        unit.BranchId == branchId && unit.Location == StockLocation.Goods && unit.Status == ProductUnitStatus.InStock);

    internal async Task<Dictionary<int, int>> AvailableAsync(
        int branchId,
        IReadOnlyDictionary<int, bool> variants,
        CancellationToken cancellationToken)
    {
        if (variants.Count == 0)
        {
            return [];
        }

        int[] ids = [.. variants.Keys];
        var levels = await _context.StockLevels.AsNoTracking()
            .Where(level => level.BranchId == branchId && ids.Contains(level.VariantId))
            .Select(level => new { level.VariantId, level.Quantity, level.ReservedQuantity })
            .ToDictionaryAsync(level => level.VariantId, cancellationToken);

        int[] serialIds = [.. variants.Where(variant => variant.Value).Select(variant => variant.Key)];
        var unitCounts = serialIds.Length == 0
            ? new Dictionary<int, int>()
            : await SellableUnits(branchId).Where(unit => serialIds.Contains(unit.VariantId))
                .GroupBy(unit => unit.VariantId)
                .Select(group => new { VariantId = group.Key, Quantity = group.Count() })
                .ToDictionaryAsync(item => item.VariantId, item => item.Quantity, cancellationToken);

        var available = new Dictionary<int, int>();
        foreach (var (id, isSerialTracked) in variants)
        {
            int quantity = levels.TryGetValue(id, out var level)
                ? (int)Math.Max(0L, (long)level.Quantity - level.ReservedQuantity)
                : 0;
            available.Add(id, isSerialTracked ? Math.Min(quantity, unitCounts.GetValueOrDefault(id)) : quantity);
        }

        return available;
    }
}
