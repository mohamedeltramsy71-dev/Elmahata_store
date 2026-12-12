using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed record AccountRoute(long AccountId, long? ShiftId = null);

public sealed record TransferOrder(int BranchId, AccountRoute From, AccountRoute To, decimal Amount,
    string Reason, decimal Fee = 0, long? FeeAccountId = null);

/// <summary>Writes under the caller's transaction. Callers commit only on success and discard failed scopes.</summary>
public sealed class MoneyPostingService(
    IAppDbContext db, IShiftRowLock shifts, IFinanceRowLocks locks, IDocumentNumberService numbers,
    ICurrentUser actor, PermissionService permissions, IClock clock, IActivityLogger activity)
{
    public async Task<MoneyTransaction> TransferAsync(TransferOrder order, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(order);
        if (order.FeeAccountId is long feeId && feeId != order.From.AccountId && feeId != order.To.AccountId)
        {
            throw new ArgumentException("The fee must be charged to a transfer endpoint.", nameof(order));
        }

        var batch = await PrepareAsync(order.BranchId, "Cashbox.Transfer", [order.From, order.To], cancellationToken);
        var plan = FinanceRules.Transfer(batch.Target(order.From), batch.Target(order.To), order.Amount, order.Fee,
            order.FeeAccountId.HasValue ? batch.Target(order.FeeAccountId == order.From.AccountId ? order.From : order.To) : null);
        return await WriteAsync(batch, plan, MoneyTransactionKind.Transfer, order.Reason, cancellationToken);
    }

    public async Task<MoneyTransaction> MoveAsync(int branchId, AccountRoute route, decimal signedAmount,
        string reason, CancellationToken cancellationToken)
    {
        var batch = await PrepareAsync(branchId, "Cashbox.Create", [route], cancellationToken);
        var plan = FinanceRules.Movement(branchId, batch.Target(route), signedAmount);
        var kind = signedAmount > 0 ? MoneyTransactionKind.Deposit : MoneyTransactionKind.Withdrawal;
        return await WriteAsync(batch, plan, kind, reason, cancellationToken);
    }

    private async Task<LockedBatch> PrepareAsync(int branchId, string permission,
        AccountRoute[] routes, CancellationToken token)
    {
        var transaction = db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Posting requires the caller's transaction.");
        if (!actor.IsAuthenticated || actor.UserId is not int userId ||
            (!actor.HasAllBranchAccess && actor.BranchId != branchId))
        {
            throw new UnauthorizedAccessException();
        }

        var access = await permissions.GetAccessAsync(userId, token);
        if (access is not { IsActive: true, MustChangePassword: false } || !access.Has(permission))
        {
            throw new UnauthorizedAccessException();
        }

        var shiftRows = new Dictionary<long, ShiftSnapshot>();
        foreach (long id in routes.Select(r => r.ShiftId).OfType<long>().Distinct().Order())
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(id);
            await shifts.AcquireAsync(id, token);
            var row = await db.Shifts.AsNoTracking().SingleOrDefaultAsync(s => s.Id == id && s.BranchId == branchId, token);
            if (row is null || row.Status != ShiftStatus.Open || row.ClosedAtUtc.HasValue)
            {
                throw new InvalidOperationException("An open shift in the same branch is required.");
            }

            if (row.CashierId != userId && !access.Has("Cashbox.UseOtherDrawer"))
            {
                throw new UnauthorizedAccessException();
            }

            shiftRows.Add(id, new(id, branchId, row.TerminalId, true));
        }

        var activation = await db.FinanceActivations.AsNoTracking().SingleOrDefaultAsync(a => a.BranchId == branchId, token);
        if (activation is null || !await db.Branches.AnyAsync(b => b.Id == branchId && b.IsActive, token))
        {
            throw new InvalidOperationException("Finance is not active for this branch.");
        }

        var accounts = await locks.AccountsAsync(branchId, routes.Select(r => r.AccountId), token);
        var walletMethods = accounts.Values.Where(a => a.Kind == AccountKind.Wallet)
            .Select(a => a.PaymentMethodId ?? 0).Distinct().ToArray();
        if (walletMethods.Length > 0 && await db.PaymentMethods.CountAsync(m =>
            walletMethods.Contains(m.Id) && m.Kind == PaymentMethodKind.Wallet && m.IsActive, token) != walletMethods.Length)
        {
            throw new InvalidOperationException("Wallet method unavailable.");
        }

        var now = clock.UtcNow;
        if (now < activation.StartedAtUtc)
        {
            throw new InvalidOperationException("Posting predates activation.");
        }

        foreach (long id in accounts.Keys)
        {
            var last = await db.MoneyEntries.AsNoTracking()
                .Where(e => e.BranchId == branchId && e.AccountId == id)
                .OrderByDescending(e => e.Id).Select(e => new { e.CreatedAtUtc, e.BalanceAfter }).FirstOrDefaultAsync(token);
            if (last?.CreatedAtUtc > now || (last?.BalanceAfter ?? 0m) != accounts[id].Balance)
            {
                throw new InvalidOperationException("Account chronology or ledger balance mismatch.");
            }
        }

        return new(transaction.TransactionId, branchId, userId, now, accounts, shiftRows);
    }

    private async Task<MoneyTransaction> WriteAsync(LockedBatch batch, PostingPlan plan,
        MoneyTransactionKind kind, string reason, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        if (reason.Length > 300 || db.Database.CurrentTransaction?.TransactionId != batch.TransactionId)
        {
            throw new InvalidOperationException("Invalid reason or transaction scope.");
        }

        ExpenseCategory? category = null;
        if (plan.FeeExpense > 0)
        {
            category = await db.ExpenseCategories.AsNoTracking().SingleAsync(c =>
                c.BranchId == batch.BranchId && c.SystemKind == ExpenseKind.TransferFee && c.IsActive, token);
        }

        var transaction = db.Database.CurrentTransaction!;
        const string checkpoint = "BeforeFinancePost";
        if (transaction.SupportsSavepoints)
        {
            await transaction.CreateSavepointAsync(checkpoint, token);
        }

        try
        {
            return await PersistAsync(batch, plan, kind, reason, category, token);
        }
        catch
        {
            // Restore the header, sequence and already flushed entries together, even on cancellation.
            // The failed scope must be discarded. Do not commit or reuse its tracked entities.
            if (transaction.SupportsSavepoints)
            {
                await transaction.RollbackToSavepointAsync(checkpoint, CancellationToken.None);
            }
            else
            {
                await transaction.RollbackAsync(CancellationToken.None);
            }

            throw;
        }
    }

    private async Task<MoneyTransaction> PersistAsync(LockedBatch batch, PostingPlan plan,
        MoneyTransactionKind kind, string reason, ExpenseCategory? category, CancellationToken token)
    {
        // All validation and balance locks precede the first sequence update.
        var number = await numbers.NextAsync(batch.BranchId, DocumentType.MoneyTransaction, token);
        var header = new MoneyTransaction
        {
            BranchId = batch.BranchId, ActorId = batch.UserId, OccurredAtUtc = batch.AtUtc,
            Number = number.Text, Kind = kind, Reason = reason.Trim(),
        };
        db.MoneyTransactions.Add(header);
        await db.SaveChangesAsync(token);

        int line = 0;
        var pending = new HashSet<long>();
        foreach (var item in plan.Entries)
        {
            // A fee can revisit an endpoint. Its ledger ID must follow the principal entry.
            if (!pending.Add(item.AccountId))
            {
                await db.SaveChangesAsync(token);
            }

            batch.Accounts[item.AccountId].Balance = item.BalanceAfter;
            db.MoneyEntries.Add(new MoneyEntry
            {
                BranchId = header.BranchId, TransactionId = header.Id, LineNo = ++line,
                AccountId = item.AccountId, ShiftId = item.ShiftId, Role = item.Role,
                SignedAmount = item.SignedAmount, BalanceAfter = item.BalanceAfter, CreatedAtUtc = header.OccurredAtUtc,
            });
        }

        if (category is not null)
        {
            db.Expenses.Add(new Expense
            {
                BranchId = header.BranchId, CategoryId = category.Id, CategoryNameSnapshot = category.Name,
                ExpenseKind = ExpenseKind.TransferFee, SignedAmount = plan.FeeExpense,
                CreatedById = header.ActorId, RecognizedAtUtc = header.OccurredAtUtc, MoneyTransactionId = header.Id,
            });
        }

        activity.Add(new ActivityEntry(ActivityActions.FinancePosted, ActivityEntityTypes.MoneyTransaction,
            header.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(header.ActorId, header.BranchId),
            NewValues = new { header.Number, header.Kind, Lines = line, plan.FeeExpense },
            Reason = header.Reason,
        });
        await db.SaveChangesAsync(token);
        return header;
    }

    private sealed record LockedBatch(Guid TransactionId, int BranchId, int UserId, DateTime AtUtc,
        IReadOnlyDictionary<long, MoneyAccount> Accounts, IReadOnlyDictionary<long, ShiftSnapshot> Shifts)
    {
        public PostingTarget Target(AccountRoute route)
        {
            var a = Accounts[route.AccountId];
            return new(new(a.Id, a.BranchId, a.Kind, a.Balance, a.TerminalId, a.PaymentMethodId, a.WalletKey, a.IsActive),
                route.ShiftId is long id ? Shifts[id] : null);
        }
    }
}
