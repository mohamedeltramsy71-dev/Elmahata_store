using Elmahata.Domain.Sales;

namespace Elmahata.Domain.Customers;

/// <summary>Calculations for a customer ledger where a positive balance is debt.</summary>
public static class CustomerLedgerRules
{
    public static decimal SignedAmount(CustomerEntryKind kind, decimal amount)
    {
        SalesMoney.Amount(amount, nameof(amount));
        ArgumentOutOfRangeException.ThrowIfZero(amount);

        return kind switch
        {
            CustomerEntryKind.Sale or CustomerEntryKind.Refund
                or CustomerEntryKind.CodReleased or CustomerEntryKind.RefusalCharge => amount,
            CustomerEntryKind.Receipt or CustomerEntryKind.Return or CustomerEntryKind.CodAssigned => -amount,
            _ => throw new ArgumentOutOfRangeException(nameof(kind), "Use Reverse for an existing entry."),
        };
    }

    public static decimal Reverse(decimal originalSignedAmount)
    {
        SalesMoney.Balance(originalSignedAmount, nameof(originalSignedAmount));
        ArgumentOutOfRangeException.ThrowIfZero(originalSignedAmount);

        return -originalSignedAmount;
    }

    public static decimal NextBalance(decimal currentBalance, decimal signedAmount)
    {
        SalesMoney.Balance(currentBalance, nameof(currentBalance));
        SalesMoney.Balance(signedAmount, nameof(signedAmount));

        return SalesMoney.Balance(currentBalance + signedAmount, nameof(signedAmount));
    }

    public static decimal MaximumCollection(decimal currentBalance) =>
        Math.Max(0m, SalesMoney.Balance(currentBalance, nameof(currentBalance)));

    public static decimal MaximumCreditRefund(decimal currentBalance) =>
        Math.Max(0m, -SalesMoney.Balance(currentBalance, nameof(currentBalance)));

    /// <summary>Uses the balance after the current return and its replacement sale, before cash is refunded.</summary>
    public static decimal MaximumReturnRefund(decimal returnCredit, decimal exchangeOffset, decimal? balanceAfterPosting)
    {
        SalesMoney.Amount(returnCredit, nameof(returnCredit));
        SalesMoney.Amount(exchangeOffset, nameof(exchangeOffset));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(exchangeOffset, returnCredit);

        decimal excess = returnCredit - exchangeOffset;

        return balanceAfterPosting is decimal balance
            ? Math.Min(excess, MaximumCreditRefund(balance))
            : excess;
    }

    public static void ValidateReturnRefund(
        decimal returnCredit,
        decimal exchangeOffset,
        decimal? balanceAfterPosting,
        decimal refund)
    {
        SalesMoney.Amount(refund, nameof(refund));
        decimal maximum = MaximumReturnRefund(returnCredit, exchangeOffset, balanceAfterPosting);

        if (refund > maximum || (balanceAfterPosting is null && refund != maximum))
        {
            throw new InvalidOperationException("The proposed refund does not settle the return within its limits.");
        }
    }
}
