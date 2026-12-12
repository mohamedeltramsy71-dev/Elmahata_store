using Elmahata.Application.Abstractions;
using Elmahata.Application.Stock;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

/// <summary>
/// Locks the rows with UPDLOCK and HOLDLOCK. HOLDLOCK keeps the lock on a row that does not exist
/// yet too, so two operations cannot both create it. The database keeps the locks until the
/// transaction ends.
/// </summary>
public sealed class StockRowLock : IStockRowLock
{
    private readonly AppDbContext _context;

    public StockRowLock(AppDbContext context)
    {
        _context = context;
    }

    public async Task LockAsync(IEnumerable<StockLockTarget> targets, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(targets);

        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Stock rows can only be locked inside a transaction.");
        }

        foreach (var target in StockLockOrder.Sort(targets))
        {
            await LockOneAsync(target, cancellationToken);
        }
    }

    private Task<int> LockOneAsync(StockLockTarget target, CancellationToken cancellationToken) =>
        target.Kind switch
        {
            StockRowKind.Goods => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [StockLevels] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId} AND [BranchId] = {target.BranchId}",
                cancellationToken),
            StockRowKind.Storage => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [StorageLevels] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId} AND [BranchId] = {target.BranchId}",
                cancellationToken),
            StockRowKind.BranchCost => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [VariantBranchCosts] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId} AND [BranchId] = {target.BranchId}",
                cancellationToken),
            StockRowKind.Damaged => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [DamagedStockLevels] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId} AND [BranchId] = {target.BranchId}",
                cancellationToken),
            _ => _context.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM [VariantCosts] WITH (UPDLOCK, HOLDLOCK) WHERE [VariantId] = {target.VariantId}",
                cancellationToken),
        };
}
