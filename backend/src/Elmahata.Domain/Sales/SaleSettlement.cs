using Elmahata.Domain.Customers;

namespace Elmahata.Domain.Sales;

public sealed record InvoiceSettlement(decimal Paid, decimal ExchangeOffset, decimal UsedAccountCredit, decimal Due);

public sealed record ExchangeSettlement(decimal Offset, decimal Difference, CustomerPaymentDirection? Direction);

/// <summary>Calculates how invoice and exchange amounts are settled at posting.</summary>
public static class SaleSettlement
{
    public static InvoiceSettlement CalculateInvoice(
        decimal total,
        IEnumerable<decimal> receipts,
        bool hasCustomer,
        bool isDelivery,
        decimal exchangeOffset = 0m,
        decimal accountCreditToUse = 0m,
        decimal accountBalanceBeforeSale = 0m)
    {
        ArgumentNullException.ThrowIfNull(receipts);
        SalesMoney.Amount(total, nameof(total));
        SalesMoney.Amount(exchangeOffset, nameof(exchangeOffset));
        SalesMoney.Amount(accountCreditToUse, nameof(accountCreditToUse));
        SalesMoney.Balance(accountBalanceBeforeSale, nameof(accountBalanceBeforeSale));

        decimal paid = 0m;
        foreach (decimal amount in receipts)
        {
            SalesMoney.Amount(amount, nameof(receipts));
            ArgumentOutOfRangeException.ThrowIfZero(amount);
            paid += amount;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(paid, total);
        }

        decimal due = total - paid - exchangeOffset - accountCreditToUse;
        if (due < 0m || accountCreditToUse > Math.Max(0m, -accountBalanceBeforeSale))
        {
            throw new InvalidOperationException("Settlement exceeds the invoice amount or available account credit.");
        }

        if (!hasCustomer && (due > 0m || isDelivery || accountCreditToUse > 0m))
        {
            throw new InvalidOperationException("Delivery, account credit, and deferred sales require a customer.");
        }

        return new InvoiceSettlement(paid, exchangeOffset, accountCreditToUse, due);
    }

    public static ExchangeSettlement CalculateExchange(decimal returnCredit, decimal replacementTotal)
    {
        SalesMoney.Amount(returnCredit, nameof(returnCredit));
        SalesMoney.Amount(replacementTotal, nameof(replacementTotal));
        decimal offset = Math.Min(returnCredit, replacementTotal);

        if (replacementTotal == returnCredit)
        {
            return new ExchangeSettlement(offset, 0m, null);
        }

        if (replacementTotal > returnCredit)
        {
            return new ExchangeSettlement(offset, replacementTotal - returnCredit, CustomerPaymentDirection.Receipt);
        }

        return new ExchangeSettlement(offset, returnCredit - replacementTotal, CustomerPaymentDirection.Refund);
    }
}
