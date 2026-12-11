using Elmahata.Application.Abstractions;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Suppliers;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Suppliers;

/// <summary>
/// Appends a branch-scoped supplier ledger entry and updates the supplier's branch balance
/// under ISupplierBalanceLock. Must be called inside a database transaction.
/// </summary>
public sealed class SupplierLedgerWriter
{
    private readonly IAppDbContext _context;
    private readonly ISupplierBalanceLock _balanceLock;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public SupplierLedgerWriter(
        IAppDbContext context,
        ISupplierBalanceLock balanceLock,
        IClock clock,
        ICurrentUser currentUser)
    {
        _context = context;
        _balanceLock = balanceLock;
        _clock = clock;
        _currentUser = currentUser;
    }

    public async Task<SupplierEntry> PostAsync(
        int supplierId,
        int branchId,
        SupplierEntryType type,
        decimal amount,
        DocumentType? sourceType = null,
        long? sourceId = null,
        long? reversalOfEntryId = null,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Supplier ledger entries must run inside a transaction.");
        }

        await _balanceLock.AcquireAsync(supplierId, branchId, cancellationToken);

        var signedAmount = SupplierLedgerRules.SignedAmount(type, amount);
        var now = _clock.UtcNow;

        var balance = await _context.SupplierBranchBalances
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                item => item.SupplierId == supplierId && item.BranchId == branchId,
                cancellationToken);

        if (balance is null)
        {
            balance = new SupplierBranchBalance
            {
                SupplierId = supplierId,
                BranchId = branchId,
                Balance = 0m,
                UpdatedAtUtc = now,
            };
            _context.SupplierBranchBalances.Add(balance);
        }

        var nextBalance = SupplierLedgerRules.NextBalance(balance.Balance, signedAmount);
        balance.Balance = nextBalance;
        balance.UpdatedAtUtc = now;

        var entry = new SupplierEntry
        {
            SupplierId = supplierId,
            BranchId = branchId,
            Type = type,
            Amount = signedAmount,
            BalanceAfter = nextBalance,
            SourceType = sourceType,
            SourceId = sourceId,
            ReversalOfEntryId = reversalOfEntryId,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(),
            CreatedAtUtc = now,
            CreatedById = _currentUser.UserId,
        };

        _context.SupplierEntries.Add(entry);

        return entry;
    }
}