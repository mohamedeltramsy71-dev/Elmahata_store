using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class FinanceBalanceQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public DateOnly? AsOf { get; init; }
}

public sealed record FinanceBalanceReport(int BranchId, DateOnly? AsOf, DateTime? ToUtcExclusive, DateTime ReadAtUtc,
    decimal CustomerReceivables, decimal CustomerCredits, decimal SupplierPayables, decimal SupplierCredits,
    decimal CarrierReceivables = 0m, decimal CarrierPayables = 0m, decimal DelegatedCodOutstanding = 0m);

public sealed record StockValueSummary(long Quantity, long ReservedQuantity, long NegativeQuantity, long UnknownCostQuantity, decimal KnownValue);

public sealed record FinanceInventoryReport(int BranchId, DateTime ValuedAtUtc, StockValueSummary Goods,
    StockValueSummary Storage, long DamagedQuantity, decimal DamagedRecordedValue);

public sealed class FinancePositionReader(IAppDbContext db, StockBranchResolver branches, IBusinessCalendarProvider calendars, IClock clock)
{
    public async Task<Result<FinanceBalanceReport>> BalancesAsync(FinanceBalanceQuery query, CancellationToken token)
    {
        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var branch = await branches.ResolveAsync(query.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<FinanceBalanceReport>.Failure(branch.Error);
        }

        var calendar = await calendars.GetAsync(token);
        var today = calendar.Today;
        if (query.AsOf is DateOnly asOf && (asOf.Year < 2 || asOf > today))
        {
            return Result<FinanceBalanceReport>.Failure(Error.Validation("اختر تاريخاً صالحاً لا يتجاوز يوم العمل الحالي."));
        }

        int id = branch.Value;
        var readAt = clock.UtcNow;
        DateTime? cutoff = query.AsOf is DateOnly end && end < today ? calendar.GetDayRange(end).EndUtc : null;
        var customers = cutoff is DateTime limit
            ? db.CustomerEntries.Where(e => e.BranchId == id && e.OccurredAtUtc < limit)
                .GroupBy(e => e.CustomerId).Select(g => g.Sum(e => e.SignedAmount))
            : db.CustomerBranchBalances.Where(b => b.BranchId == id).Select(b => b.Balance);
        var suppliers = cutoff is DateTime supplierLimit
            ? db.SupplierEntries.Where(e => e.BranchId == id && e.CreatedAtUtc < supplierLimit)
                .GroupBy(e => e.SupplierId).Select(g => g.Sum(e => e.Amount))
            : db.SupplierBranchBalances.Where(b => b.BranchId == id).Select(b => b.Balance);
        var customerAmounts = await customers.ToListAsync(token);
        var supplierAmounts = await suppliers.ToListAsync(token);
        var carriers = cutoff is DateTime carrierLimit
            ? db.CarrierEntries.Where(row => row.BranchId == id && row.OccurredAtUtc < carrierLimit)
                .GroupBy(row => row.CompanyId).Select(group => group.Sum(row => row.SignedAmount))
            : db.CarrierBranchBalances.Where(row => row.BranchId == id).Select(row => row.Balance);
        var carrierAmounts = await carriers.ToListAsync(token);
        var delegated = await (from effect in db.ShippingCustomerEffects.AsNoTracking()
                               join order in db.ShippingOrders.AsNoTracking() on effect.ShippingOrderId equals order.Id
                               where effect.BranchId == id && order.BranchId == id &&
                                   (effect.Kind == ShippingCustomerEffectKind.CodAssigned || effect.Kind == ShippingCustomerEffectKind.CodReleased) &&
                                   (cutoff == null || effect.CreatedAtUtc < cutoff) &&
                                   (order.DeliveredAtUtc == null || (cutoff != null && order.DeliveredAtUtc >= cutoff))
                               select -effect.SignedAmount).SumAsync(token);
        await snapshot.CommitAsync(token);

        return Result<FinanceBalanceReport>.Success(new(id, query.AsOf, cutoff, readAt,
            customerAmounts.Sum(b => Math.Max(0m, b)), customerAmounts.Sum(b => Math.Max(0m, -b)),
            supplierAmounts.Sum(b => Math.Max(0m, b)), supplierAmounts.Sum(b => Math.Max(0m, -b)),
            carrierAmounts.Sum(b => Math.Max(0m, b)), carrierAmounts.Sum(b => Math.Max(0m, -b)), delegated));
    }

    public async Task<Result<FinanceInventoryReport>> InventoryAsync(int? branchId, CancellationToken token)
    {
        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<FinanceInventoryReport>.Failure(branch.Error);
        }

        int id = branch.Value;
        var valuedAt = clock.UtcNow;
        var costs = db.VariantBranchCosts.Where(c => c.BranchId == id);
        var goods = from level in db.StockLevels
                    where level.BranchId == id && !level.Variant.Product.IsSerialTracked
                    join cost in costs on level.VariantId equals cost.VariantId into matchingCosts
                    from cost in matchingCosts.DefaultIfEmpty()
                    select new BulkQuantity { Quantity = level.Quantity, Reserved = level.ReservedQuantity, Cost = (decimal?)cost.AverageCost };
        var storage = from level in db.StorageLevels
                      where level.BranchId == id && !level.Variant.Product.IsSerialTracked
                      join cost in costs on level.VariantId equals cost.VariantId into matchingCosts
                      from cost in matchingCosts.DefaultIfEmpty()
                      select new BulkQuantity { Quantity = level.Quantity, Reserved = 0, Cost = (decimal?)cost.AverageCost };
        var goodsValue = await ValueBulkAsync(goods, token);
        var storageValue = await ValueBulkAsync(storage, token);

        var units = await db.ProductUnits.Where(u => u.BranchId == id && u.Variant.Product.IsSerialTracked
                && (u.Status == ProductUnitStatus.InStock || u.Status == ProductUnitStatus.Defective))
            .GroupBy(u => u.Status == ProductUnitStatus.Defective ? StockLocation.Damaged : u.Location)
            .Select(g => new { Location = g.Key, Quantity = g.LongCount(), Value = g.Sum(u => u.UnitCost) }).ToListAsync(token);
        var damaged = await db.DamagedStockLevels.Where(l => l.BranchId == id && !l.Variant.Product.IsSerialTracked)
            .GroupBy(_ => 1).Select(g => new { Quantity = g.Sum(l => (long)l.Quantity), Value = g.Sum(l => l.CarryingCost) })
            .SingleOrDefaultAsync(token);
        await snapshot.CommitAsync(token);

        var goodsUnits = units.SingleOrDefault(u => u.Location == StockLocation.Goods);
        var storageUnits = units.SingleOrDefault(u => u.Location == StockLocation.Storage);
        var damagedUnits = units.SingleOrDefault(u => u.Location == StockLocation.Damaged);
        return Result<FinanceInventoryReport>.Success(new(id, valuedAt,
            WithUnits(goodsValue, goodsUnits?.Quantity ?? 0, goodsUnits?.Value ?? 0m),
            WithUnits(storageValue, storageUnits?.Quantity ?? 0, storageUnits?.Value ?? 0m),
            (damaged?.Quantity ?? 0) + (damagedUnits?.Quantity ?? 0), (damaged?.Value ?? 0m) + (damagedUnits?.Value ?? 0m)));
    }

    private static async Task<StockValueSummary> ValueBulkAsync(IQueryable<BulkQuantity> source, CancellationToken token) =>
        await source.GroupBy(_ => 1).Select(g => new StockValueSummary(g.Sum(l => (long)l.Quantity),
            g.Sum(l => (long)l.Reserved), g.Sum(l => l.Quantity < 0 ? -(long)l.Quantity : 0L),
            g.Sum(l => l.Quantity > 0 && l.Cost == null ? (long)l.Quantity : 0L),
            g.Sum(l => l.Quantity > 0 ? l.Quantity * (l.Cost ?? 0m) : 0m))).SingleOrDefaultAsync(token) ?? new(0, 0, 0, 0, 0m);

    private static StockValueSummary WithUnits(StockValueSummary bulk, long quantity, decimal value) =>
        bulk with { Quantity = bulk.Quantity + quantity, KnownValue = bulk.KnownValue + value };

    private sealed class BulkQuantity
    {
        public int Quantity { get; init; }
        public int Reserved { get; init; }
        public decimal? Cost { get; init; }
    }
}
