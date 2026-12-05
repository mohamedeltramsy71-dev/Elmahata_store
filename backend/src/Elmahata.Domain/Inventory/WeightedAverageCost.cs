using Elmahata.Domain.Common;

namespace Elmahata.Domain.Inventory;

/// <summary>The weighted average cost of a variant, kept for each branch and for the company.</summary>
public static class WeightedAverageCost
{
    /// <summary>The average of a branch after stock comes in.</summary>
    /// <param name="currentQuantity">Goods and storage of the branch together.</param>
    /// <param name="currentAverage">The average of the branch before the stock comes in.</param>
    /// <param name="incomingQuantity">More than zero.</param>
    /// <param name="incomingCost">The cost of one incoming piece, never negative.</param>
    public static decimal AfterReceipt(
        int currentQuantity,
        decimal currentAverage,
        int incomingQuantity,
        decimal incomingCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(incomingQuantity);
        ArgumentOutOfRangeException.ThrowIfNegative(incomingCost);

        // Nothing is left to average with.
        if (currentQuantity <= 0)
        {
            return Money.Round4(incomingCost);
        }

        var value = (currentQuantity * currentAverage) + (incomingQuantity * incomingCost);

        return Money.Round4(value / ((decimal)currentQuantity + incomingQuantity));
    }

    /// <summary>
    /// The average of the company, weighted by what each branch has. Null when no branch has
    /// any stock, and then the caller decides what the cost stays.
    /// </summary>
    public static decimal? ForCompany(IEnumerable<(int Quantity, decimal AverageCost)> branches)
    {
        ArgumentNullException.ThrowIfNull(branches);

        var value = 0m;
        var quantity = 0m;

        // A branch that sold more than it had does not count.
        foreach (var branch in branches.Where(branch => branch.Quantity > 0))
        {
            value += branch.Quantity * branch.AverageCost;
            quantity += branch.Quantity;
        }

        return quantity == 0m ? null : Money.Round4(value / quantity);
    }
}
