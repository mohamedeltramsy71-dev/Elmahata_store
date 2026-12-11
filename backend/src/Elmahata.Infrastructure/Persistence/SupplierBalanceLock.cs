using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence;

/// <summary>
/// Locks a supplier's branch balance using UPDLOCK and HOLDLOCK so concurrent ledger
/// writes for the same (SupplierId, BranchId) run one at a time, even before the row exists.
/// </summary>
public sealed class SupplierBalanceLock : ISupplierBalanceLock
{
    private readonly AppDbContext _context;

    public SupplierBalanceLock(AppDbContext context)
    {
        _context = context;
    }

    public async Task AcquireAsync(int supplierId, int branchId, CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("A supplier balance can only be locked inside a transaction.");
        }

        _ = await _context.Database
            .SqlQuery<int>(
                $"SELECT 1 AS [Value] FROM [dbo].[SupplierBranchBalances] WITH (UPDLOCK, HOLDLOCK) WHERE [SupplierId] = {supplierId} AND [BranchId] = {branchId}")
            .ToListAsync(cancellationToken);
    }
}
