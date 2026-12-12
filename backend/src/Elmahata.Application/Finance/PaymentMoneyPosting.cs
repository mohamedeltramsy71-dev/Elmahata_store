using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

/// <summary>Mirrors customer and supplier payments within the original payment transaction.</summary>
public sealed class PaymentMoneyPosting(IAppDbContext db, IFinanceRowLocks locks, IClock clock)
{
    public sealed record Preparation(DateTime AtUtc, Guid TransactionId, MoneyAccount? Account = null,
        PlannedEntry? Entry = null, long? ReversalOfId = null);

    internal sealed record Line(PaymentMethodKind Kind, int MethodId, long? WalletAccountId,
        decimal SignedAmount, long? OriginalPaymentId = null, long? OriginalSupplierPaymentId = null)
    {
        internal Line(PaymentMethodKind kind, int methodId, long? walletAccountId,
            CustomerPaymentDirection direction, decimal amount, long? originalPaymentId = null)
            : this(kind, methodId, walletAccountId, FinanceRules.CustomerAmount(direction, amount), originalPaymentId)
        {
        }
    }

    // The source service already owns the shift and customer locks and checks the source permission.
    public async Task<Result<Preparation>> PrepareAsync(Shift shift, PaymentMethodKind kind, int methodId,
        long? selectedWalletId, CustomerPaymentDirection direction, decimal amount, long? originalPaymentId,
        CancellationToken token)
    {
        var result = await PrepareBatchAsync(shift, [new(kind, methodId, selectedWalletId, direction, amount, originalPaymentId)], token);
        return result.IsSuccess ? Result<Preparation>.Success(result.Value.Single()) : Result<Preparation>.Failure(result.Error);
    }

    internal Task<Result<IReadOnlyList<Preparation>>> PrepareBatchAsync(Shift shift,
        IReadOnlyList<Line> lines, CancellationToken token) =>
        PrepareBatchAsync(shift.BranchId, shift, lines, requestedAtUtc: null, token);

    internal async Task<Result<Preparation>> PrepareSupplierAsync(int branchId, Shift? shift, PaymentMethodKind kind,
        int methodId, long? walletId, SupplierPaymentDirection direction, decimal amount, long? voidPaymentId,
        DateTime? requestedAtUtc, CancellationToken token)
    {
        decimal signedAmount = FinanceRules.SupplierAmount(direction, amount) * (voidPaymentId.HasValue ? -1m : 1m);
        var result = await PrepareBatchAsync(branchId, shift,
            [new(kind, methodId, walletId, signedAmount, OriginalSupplierPaymentId: voidPaymentId)], requestedAtUtc, token);
        return result.IsSuccess ? Result<Preparation>.Success(result.Value.Single()) : Result<Preparation>.Failure(result.Error);
    }

    private async Task<Result<IReadOnlyList<Preparation>>> PrepareBatchAsync(int branchId, Shift? shift,
        IReadOnlyList<Line> lines, DateTime? requestedAtUtc, CancellationToken token)
    {
        if (lines.Count == 0)
        {
            return Result<IReadOnlyList<Preparation>>.Success([]);
        }

        var transaction = db.Database.CurrentTransaction
            ?? throw new InvalidOperationException("Payment requires a transaction.");
        var activation = await db.FinanceActivations.AsNoTracking()
            .SingleOrDefaultAsync(a => a.BranchId == branchId, token);
        if (activation is null)
        {
            var preparation = new Preparation(requestedAtUtc ?? clock.UtcNow, transaction.TransactionId);
            return Result<IReadOnlyList<Preparation>>.Success(lines.Select(_ => preparation).ToArray());
        }

        if (shift is not null && (shift.BranchId != branchId || shift.Status != ShiftStatus.Open || shift.ClosedAtUtc.HasValue))
        {
            return Unavailable("الوردية مغلقة.");
        }

        var ids = new List<long>(lines.Count);
        foreach (var line in lines)
        {
            var (kind, methodId, selectedWalletId, _, _, _) = line;
            var candidates = db.MoneyAccounts.Where(a => a.BranchId == branchId && a.IsActive);
            if (kind == PaymentMethodKind.Cash && selectedWalletId is null && shift is not null)
            {
                candidates = candidates.Where(a => a.Kind == AccountKind.Drawer && a.TerminalId == shift.TerminalId);
            }
            else if (kind == PaymentMethodKind.Wallet)
            {
                candidates = candidates.Where(a => a.Kind == AccountKind.Wallet && a.PaymentMethodId == methodId
                    && (!selectedWalletId.HasValue || a.Id == selectedWalletId.Value));
            }
            else
            {
                return Unavailable("وسيلة الدفع أو الحساب المحدد غير مدعوم.");
            }

            var matchedIds = await candidates.OrderBy(a => a.Id).Select(a => a.Id).Take(2).ToListAsync(token);
            if (matchedIds.Count != 1)
            {
                return Unavailable("حدد حساب دفع نشطًا مطابقًا للوسيلة في الفرع.");
            }

            ids.Add(matchedIds[0]);
        }

        IReadOnlyDictionary<long, MoneyAccount> accounts;
        try
        {
            accounts = await locks.AccountsAsync(branchId, ids, token);
        }
        catch (InvalidOperationException e) when (e.Message == "Account unavailable.")
        {
            return Unavailable("الحساب المالي غير متاح.");
        }

        var clockNow = clock.UtcNow;
        var now = requestedAtUtc ?? clockNow;
        if (now > clockNow || (shift is not null && now < shift.OpenedAtUtc))
        {
            return Unavailable("تاريخ الدفع خارج وقت الوردية أو في المستقبل.");
        }
        var projected = new Dictionary<long, decimal>();
        var preparations = new List<Preparation>(lines.Count);
        for (int index = 0; index < lines.Count; index++)
        {
            var (kind, methodId, _, signed, originalPaymentId, originalSupplierPaymentId) = lines[index];
            var account = accounts[ids[index]];
            bool matches = kind == PaymentMethodKind.Cash
                ? account.Kind == AccountKind.Drawer && account.TerminalId == shift?.TerminalId
                : account.Kind == AccountKind.Wallet && account.PaymentMethodId == methodId;
            if (!matches)
            {
                return Unavailable("الحساب المالي لم يعد مطابقًا لوسيلة الدفع.");
            }


            if (!projected.TryGetValue(account.Id, out decimal balance))
            {
                var last = await db.MoneyEntries.AsNoTracking().Where(e => e.BranchId == branchId && e.AccountId == account.Id)
                .OrderByDescending(e => e.Id).Select(e => new { e.CreatedAtUtc, e.BalanceAfter }).FirstOrDefaultAsync(token);
                if (now < activation.StartedAtUtc || last?.CreatedAtUtc > now || account.Balance != (last?.BalanceAfter ?? 0m))
                {
                    return Unavailable("راجع تاريخ الدفتر ورصيد الحساب قبل الترحيل.");
                }

                balance = account.Balance;
            }

            var target = new PostingTarget(
                new(account.Id, branchId, account.Kind, balance, account.TerminalId, account.PaymentMethodId, account.WalletKey),
                shift is null ? null : new(shift.Id, branchId, shift.TerminalId, true));
            PlannedEntry entry;
            try
            {
                entry = FinanceRules.Movement(branchId, target, signed).Entries.Single();
            }
            catch (InvalidOperationException e) when (e.Message == "Insufficient funds.")
            {
                return Result<IReadOnlyList<Preparation>>.Failure(Error.Conflict("الرصيد المالي المتاح لا يكفي.", "finance_insufficient_funds"));
            }
            catch (ArgumentOutOfRangeException)
            {
                return Unavailable("الرصيد الناتج يتجاوز الحد المسموح.");
            }

            long? reversalOfId = originalPaymentId is long original
                ? await db.MoneyTransactions.AsNoTracking().Where(t => t.BranchId == branchId && t.CustomerPaymentId == original)
                    .Select(t => (long?)t.Id).SingleOrDefaultAsync(token)
                : null;
            if (originalSupplierPaymentId is long supplierPayment)
            {
                reversalOfId = await db.MoneyTransactions.AsNoTracking().Where(t => t.BranchId == branchId
                        && t.SupplierPaymentId == supplierPayment && t.SourceEvent == SupplierMoneyEvent.Posted)
                    .Select(t => (long?)t.Id).SingleOrDefaultAsync(token);
            }

            if (originalPaymentId.HasValue || originalSupplierPaymentId.HasValue)
            {
                entry = entry with { Role = EntryRole.Reversal };
            }

            projected[account.Id] = entry.BalanceAfter;
            preparations.Add(new(now, transaction.TransactionId, account, entry, reversalOfId));
        }

        return Result<IReadOnlyList<Preparation>>.Success(preparations);
    }

    public async Task PostAsync(Preparation prepared, CustomerPayment payment, CancellationToken token)
    {
        if (prepared.Account is not { } account || prepared.Entry is not { } entry)
        {
            return;
        }

        if (db.Database.CurrentTransaction?.TransactionId != prepared.TransactionId ||
            account.BranchId != payment.BranchId || entry.ShiftId != payment.ShiftId ||
            entry.SignedAmount != FinanceRules.CustomerAmount(payment.Direction, payment.Amount) ||
            prepared.AtUtc != payment.PostedAtUtc || payment.Id <= 0)
        {
            throw new InvalidOperationException("Payment does not match its prepared ledger entry.");
        }

        var header = new MoneyTransaction
        {
            BranchId = payment.BranchId, Kind = MoneyTransactionKind.CustomerPayment, OccurredAtUtc = payment.PostedAtUtc,
            ActorId = payment.PostedById, CustomerPaymentId = payment.Id, ReversalOfId = prepared.ReversalOfId,
            Reason = payment.Reason, Reference = payment.WalletReference,
        };
        await PersistAsync(header, account, entry, token);
    }

    internal async Task PostSupplierAsync(Preparation prepared, SupplierPayment payment, int actorId,
        SupplierMoneyEvent sourceEvent, CancellationToken token)
    {
        if (prepared.Account is not { } account || prepared.Entry is not { } entry)
        {
            return;
        }

        bool reverse = sourceEvent == SupplierMoneyEvent.Voided;
        decimal signed = FinanceRules.SupplierAmount(payment.Direction, payment.Amount) * (reverse ? -1m : 1m);
        if (db.Database.CurrentTransaction?.TransactionId != prepared.TransactionId ||
            account.BranchId != payment.BranchId || entry.SignedAmount != signed || payment.Id <= 0 ||
            (!reverse && (entry.ShiftId != payment.ShiftId || prepared.AtUtc != payment.PaidAtUtc)))
        {
            throw new InvalidOperationException("Supplier payment does not match its prepared ledger entry.");
        }

        var header = new MoneyTransaction
        {
            BranchId = payment.BranchId, Kind = MoneyTransactionKind.SupplierPayment, OccurredAtUtc = prepared.AtUtc,
            ActorId = actorId, SupplierPaymentId = payment.Id, SourceEvent = sourceEvent, ReversalOfId = prepared.ReversalOfId,
            Reason = reverse ? payment.VoidReason : payment.Notes, Reference = reverse ? null : payment.Reference,
        };
        await PersistAsync(header, account, entry, token);
    }

    private async Task PersistAsync(MoneyTransaction header, MoneyAccount account, PlannedEntry entry, CancellationToken token)
    {
        db.MoneyTransactions.Add(header);
        await db.SaveChangesAsync(token);

        account.Balance = entry.BalanceAfter;
        db.MoneyEntries.Add(new MoneyEntry
        {
            BranchId = header.BranchId, TransactionId = header.Id, AccountId = account.Id, ShiftId = entry.ShiftId,
            LineNo = 1, Role = entry.Role, SignedAmount = entry.SignedAmount, BalanceAfter = entry.BalanceAfter,
            CreatedAtUtc = header.OccurredAtUtc,
        });
    }

    private static Result<IReadOnlyList<Preparation>> Unavailable(string message) =>
        Result<IReadOnlyList<Preparation>>.Failure(Error.Conflict(message, "finance_account_unavailable"));
}
