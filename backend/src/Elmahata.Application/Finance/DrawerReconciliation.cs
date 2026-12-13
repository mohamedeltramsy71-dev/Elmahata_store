using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

/// <summary>Reconciles a counted drawer inside the shift transaction.</summary>
public sealed class DrawerReconciliation(IAppDbContext db, IFinanceRowLocks locks,
    PermissionService permissions, IDocumentNumberService numbers, IClock clock)
{
    public sealed record Count(MoneyAccount? Account, decimal Actual, decimal Difference, DateTime AtUtc,
        string? Reason, Guid TransactionId);

    public Task<bool> IsActiveAsync(int branchId, CancellationToken token) =>
        db.FinanceActivations.AnyAsync(a => a.BranchId == branchId, token);

    public Task LockActivationAsync(int branchId, CancellationToken token) => locks.ActivationAsync(branchId, token);

    public Task LockTerminalAsync(int terminalId, CancellationToken token) => locks.DrawerTerminalAsync(terminalId, token);

    public async Task<Result<Count>> PrepareAsync(int branchId, int terminalId, int actorId, decimal actual,
        string? notes, CancellationToken token, decimal? expected = null, string? newDrawerName = null)
    {
        var transaction = db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Drawer counts require a transaction.");
        var started = await db.FinanceActivations.AsNoTracking().Where(a => a.BranchId == branchId)
            .Select(a => (DateTime?)a.StartedAtUtc).SingleOrDefaultAsync(token);
        if (started is null)
        {
            return Result<Count>.Success(new(null, actual, 0, clock.UtcNow, null, transaction.TransactionId));
        }

        var existing = await db.MoneyAccounts.AsNoTracking()
            .SingleOrDefaultAsync(a => a.BranchId == branchId && a.TerminalId == terminalId
                && a.Kind == AccountKind.Drawer, token);
        MoneyAccount account;
        if (existing is { IsActive: true })
        {
            var rows = await locks.AccountsAsync(branchId, [existing.Id], token);
            account = rows[existing.Id];
        }
        else if (existing is null && newDrawerName is not null)
        {
            account = new MoneyAccount
            {
                BranchId = branchId, TerminalId = terminalId, Kind = AccountKind.Drawer, Name = newDrawerName,
            };
        }
        else
        {
            return Conflict("درج الجهاز غير متاح.", "finance_drawer_unavailable");
        }

        var now = clock.UtcNow;
        var last = account.Id > 0
            ? await db.MoneyEntries.AsNoTracking().Where(e => e.AccountId == account.Id && e.BranchId == branchId)
                .OrderByDescending(e => e.Id).Select(e => new { e.BalanceAfter, e.CreatedAtUtc }).FirstOrDefaultAsync(token)
            : null;
        if (now < started || last?.CreatedAtUtc > now || (last?.BalanceAfter ?? 0m) != account.Balance
            || (expected.HasValue && expected.Value != account.Balance))
        {
            return Conflict("رصيد الدرج لا يطابق الدفتر أو النقد المتوقع.", "finance_drawer_balance_mismatch");
        }

        if (actual != account.Balance)
        {
            if (string.IsNullOrWhiteSpace(notes))
            {
                return Conflict("سجّل سبب فرق الجرد.", "finance_count_reason_required");
            }

            var access = await permissions.GetAccessAsync(actorId, token);
            if (access is not { IsActive: true, MustChangePassword: false } || !access.Has("Cashbox.Reconcile"))
            {
                return Result<Count>.Failure(Error.Forbidden("تسوية فرق الجرد تتطلب صلاحية تسوية الدرج."));
            }
        }

        if (account.Id == 0)
        {
            db.MoneyAccounts.Add(account);
        }

        return Result<Count>.Success(new(account, actual, actual - account.Balance, now, notes, transaction.TransactionId));
    }

    public async Task PostAsync(Count count, Shift shift, int actorId, CancellationToken token)
    {
        if (count.Account is not { } account || count.Difference == 0)
        {
            return;
        }

        if (db.Database.CurrentTransaction?.TransactionId != count.TransactionId
            || account.BranchId != shift.BranchId || account.TerminalId != shift.TerminalId || account.Id <= 0
            || shift.Id <= 0 || count.Actual - account.Balance != count.Difference)
        {
            throw new InvalidOperationException("The drawer count no longer matches its shift or balance.");
        }

        var number = await numbers.NextAsync(shift.BranchId, DocumentType.MoneyTransaction, token);
        var header = new MoneyTransaction
        {
            BranchId = shift.BranchId, ActorId = actorId, Number = number.Text, Kind = MoneyTransactionKind.CountAdjustment,
            OccurredAtUtc = count.AtUtc, Reason = count.Reason,
            Reference = shift.Status == ShiftStatus.Closed ? "ShiftClose" : "ShiftOpen",
        };
        db.MoneyTransactions.Add(header);
        await db.SaveChangesAsync(token);

        account.Balance = count.Actual;
        db.MoneyEntries.Add(new MoneyEntry
        {
            BranchId = shift.BranchId, TransactionId = header.Id, AccountId = account.Id, ShiftId = shift.Id,
            LineNo = 1, SignedAmount = count.Difference, BalanceAfter = count.Actual,
            Role = count.Difference > 0 ? EntryRole.Receipt : EntryRole.Payment, CreatedAtUtc = count.AtUtc,
        });
    }

    private static Result<Count> Conflict(string message, string code) =>
        Result<Count>.Failure(Error.Conflict(message, code));
}
