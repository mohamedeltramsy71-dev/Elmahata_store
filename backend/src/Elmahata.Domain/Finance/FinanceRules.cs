using Elmahata.Domain.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;

namespace Elmahata.Domain.Finance;

public enum AccountKind { Drawer = 1, Wallet = 2 }
public enum EntryRole { Receipt = 1, Payment, TransferOut, TransferIn, Fee, Reversal, FeeRefund }

/// <summary>Current account and optional shift information read under the caller's locks.</summary>
public sealed record AccountSnapshot(long Id, int BranchId, AccountKind Kind, decimal Balance,
    int? TerminalId = null, int? PaymentMethodId = null, string? WalletKey = null, bool Active = true);

public sealed record ShiftSnapshot(long Id, int BranchId, int TerminalId, bool Open);
public sealed record PostingTarget(AccountSnapshot Account, ShiftSnapshot? Shift = null);
public sealed record PlannedEntry(long AccountId, long? ShiftId, EntryRole Role, decimal SignedAmount, decimal BalanceAfter);

public sealed class PostingPlan
{
    public static PostingPlan FromRecordedEntries(int branchId, IEnumerable<PlannedEntry> entries) =>
        new(branchId, entries.ToList());

    internal PostingPlan(int branchId, List<PlannedEntry> entries)
    {
        BranchId = branchId;
        Entries = entries.AsReadOnly();
    }

    public int BranchId { get; }
    public IReadOnlyList<PlannedEntry> Entries { get; }
    public decimal FeeExpense => -Entries.Where(e => e.Role is EntryRole.Fee or EntryRole.FeeRefund).Sum(e => e.SignedAmount);
}

public static class FinanceRules
{
    public static (decimal Expected, decimal Actual, decimal Difference) CountDrawer(
        decimal opening, IEnumerable<decimal> signedOperationalEntries, decimal actual)
    {
        decimal expected = Amount(opening, true);
        Amount(actual, true);
        foreach (decimal entry in signedOperationalEntries)
        {
            Amount(decimal.Abs(entry));
            expected += entry;
        }

        return (Amount(expected, true), actual, actual - expected);
    }

    internal static decimal Amount(decimal value, bool allowZero = false)
    {
        if (value < 0 || (!allowZero && value == 0) || value > 9_999_999_999_999_999.99m || Money.Round2(value) != value)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        return value;
    }

    public static decimal CustomerAmount(CustomerPaymentDirection direction, decimal amount) => direction switch
    {
        CustomerPaymentDirection.Receipt => Amount(amount),
        CustomerPaymentDirection.Refund => -Amount(amount),
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };

    public static decimal SupplierAmount(SupplierPaymentDirection direction, decimal amount) => direction switch
    {
        SupplierPaymentDirection.ToSupplier => -Amount(amount),
        SupplierPaymentDirection.FromSupplier => Amount(amount),
        _ => throw new ArgumentOutOfRangeException(nameof(direction)),
    };

    public static void ValidateMethod(AccountSnapshot account, PaymentMethodKind kind, int methodId)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(methodId);
        if (!(kind == PaymentMethodKind.Cash && account.Kind == AccountKind.Drawer)
            && !(kind == PaymentMethodKind.Wallet && account.Kind == AccountKind.Wallet && account.PaymentMethodId == methodId))
        {
            throw new ArgumentException("Payment method does not match the account.", nameof(kind));
        }
    }

    public static PostingPlan Movement(int branchId, PostingTarget target, decimal signedAmount) =>
        Plan(branchId, (target, signedAmount > 0 ? EntryRole.Receipt : EntryRole.Payment, signedAmount));

    public static PostingPlan Transfer(PostingTarget from, PostingTarget to, decimal amount,
        decimal fee = 0, PostingTarget? feePayer = null)
    {
        Amount(amount);
        Amount(fee, true);
        if (from.Account.Id == to.Account.Id || (fee > 0) != (feePayer is not null))
        {
            throw new ArgumentException("Use distinct accounts and specify a fee payer exactly when a fee applies.");
        }

        var debit = (from, EntryRole.TransferOut, -amount);
        var credit = (to, EntryRole.TransferIn, amount);
        return feePayer is null ? Plan(from.Account.BranchId, debit, credit)
            : Plan(from.Account.BranchId, debit, credit, (feePayer, EntryRole.Fee, -fee));
    }

    // The caller checks the unique source reference and supplies current, locked targets.
    public static PostingPlan Reverse(PostingPlan original, PostingTarget execution, PostingTarget? returnTo = null,
        PostingTarget? recoveredFeeTarget = null, bool alreadyReversed = false, bool feeAlreadyRefunded = false)
    {
        var first = original.Entries[0];
        if (alreadyReversed || first.Role is not (EntryRole.Receipt or EntryRole.Payment or EntryRole.TransferOut))
        {
            throw new InvalidOperationException("Not an unreversed original.");
        }

        if (first.Role != EntryRole.TransferOut)
        {
            if (returnTo is not null || recoveredFeeTarget is not null)
            {
                throw new ArgumentException("A single movement has one reversal target.");
            }

            return Plan(original.BranchId, (execution, EntryRole.Reversal, -first.SignedAmount));
        }

        if (execution.Account.Id != original.Entries[1].AccountId || returnTo?.Account.Id != first.AccountId)
        {
            throw new ArgumentException("Reverse the original transfer endpoints.");
        }

        var credit = (returnTo, EntryRole.Reversal, -first.SignedAmount);
        var debit = (execution, EntryRole.Reversal, first.SignedAmount);
        if (recoveredFeeTarget is null)
        {
            return Plan(original.BranchId, debit, credit);
        }

        // Credit a recovered fee before debiting the destination, including a fee it paid itself.
        return Plan(original.BranchId, RefundLine(original, recoveredFeeTarget, feeAlreadyRefunded), debit, credit);
    }

    public static PostingPlan RefundFee(PostingPlan original, PostingTarget target, bool alreadyRefunded) =>
        Plan(original.BranchId, RefundLine(original, target, alreadyRefunded));

    private static (PostingTarget, EntryRole, decimal) RefundLine(PostingPlan original, PostingTarget target, bool alreadyRefunded)
    {
        if (alreadyRefunded || original.FeeExpense <= 0)
        {
            throw new InvalidOperationException("No refundable fee.");
        }

        return (target, EntryRole.FeeRefund, original.FeeExpense);
    }

    private static PostingPlan Plan(int branchId, params (PostingTarget Target, EntryRole Role, decimal Delta)[] lines)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(branchId);
        var balances = new Dictionary<long, (PostingTarget Target, decimal Balance)>();
        var entries = new List<PlannedEntry>();
        foreach (var (target, role, delta) in lines)
        {
            var account = target.Account;
            var shift = target.Shift;
            if (!account.Active || account.Id <= 0 || account.BranchId != branchId ||
                (shift is not null && (!shift.Open || shift.Id <= 0 || shift.BranchId != branchId || shift.TerminalId <= 0)))
            {
                throw new ArgumentException("Invalid account or shift.");
            }

            bool valid = account.Kind switch
            {
                AccountKind.Drawer => account.TerminalId is > 0 && shift?.TerminalId == account.TerminalId
                    && account.PaymentMethodId is null && account.WalletKey is null,
                AccountKind.Wallet => account.TerminalId is null && account.PaymentMethodId is > 0
                    && !string.IsNullOrWhiteSpace(account.WalletKey),
                _ => false,
            };
            if (!valid)
            {
                throw new ArgumentException("Invalid drawer or wallet details.");
            }

            Amount(decimal.Abs(delta));
            var balance = Amount(account.Balance, true);
            if (balances.TryGetValue(account.Id, out var prior))
            {
                if (prior.Target != target)
                {
                    throw new ArgumentException("Conflicting account snapshots.");
                }

                balance = prior.Balance;
            }

            if (balance + delta < 0)
            {
                throw new InvalidOperationException("Insufficient funds.");
            }

            var after = Amount(balance + delta, true);
            balances[account.Id] = (target, after);
            entries.Add(new(account.Id, shift?.Id, role, delta, after));
        }

        return new PostingPlan(branchId, entries);
    }
}
