using Elmahata.Domain.Common;

namespace Elmahata.Domain.Purchasing;

/// <summary>Pure calculations for purchase invoices and purchase returns.</summary>
public static class PurchaseCalculator
{
    /// <summary>Calculates the rounded total for a single line.</summary>
    public static decimal LineTotal(int quantity, decimal unitCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(unitCost);

        return Money.Round2(quantity * unitCost);
    }

    /// <summary>Sums line totals with standard monetary rounding.</summary>
    public static decimal InvoiceTotal(IEnumerable<decimal> lineTotals)
    {
        ArgumentNullException.ThrowIfNull(lineTotals);

        decimal total = 0m;
        foreach (decimal lineTotal in lineTotals)
        {
            total += lineTotal;
        }

        return Money.Round2(total);
    }

    /// <summary>Returns how many units remain returnable on a purchase invoice line.</summary>
    public static int ReturnableQuantity(int purchasedQuantity, int alreadyReturnedQuantity)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(purchasedQuantity);
        ArgumentOutOfRangeException.ThrowIfNegative(alreadyReturnedQuantity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(alreadyReturnedQuantity, purchasedQuantity);

        return purchasedQuantity - alreadyReturnedQuantity;
    }
}
