using System.Numerics;

namespace Elmahata.Domain.Sales;

public sealed record SaleReturnAmounts(decimal NetRefund, decimal ReversedCost);

public sealed record SerialNetAmount(long ProductUnitId, decimal NetAmount);

/// <summary>Calculates returns and fixes the monetary share of each serialized piece at sale time.</summary>
public static class SaleReturnCalculator
{
    public static SaleReturnAmounts CalculateQuantityReturn(
        int soldQuantity,
        int alreadyReturned,
        int quantity,
        decimal originalNet,
        decimal originalCost)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(soldQuantity);
        ArgumentOutOfRangeException.ThrowIfNegative(alreadyReturned);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(alreadyReturned, soldQuantity);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(quantity);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(quantity, soldQuantity - alreadyReturned);
        SalesMoney.Amount(originalNet, nameof(originalNet));
        SalesMoney.Cost(originalCost, nameof(originalCost));

        return new SaleReturnAmounts(
            IncrementalShare(originalNet, 100m, soldQuantity, alreadyReturned, quantity),
            IncrementalShare(originalCost, 10_000m, soldQuantity, alreadyReturned, quantity));
    }

    public static IReadOnlyList<SerialNetAmount> AllocateSerialNet(
        decimal lineNet, int soldQuantity, IEnumerable<long> productUnitIds)
    {
        ArgumentNullException.ThrowIfNull(productUnitIds);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(soldQuantity);
        SalesMoney.Amount(lineNet, nameof(lineNet));

        var ids = productUnitIds.Order().ToArray();
        if (ids.Length != soldQuantity || ids[0] <= 0 || ids.Distinct().Count() != ids.Length)
        {
            throw new ArgumentException("The sale quantity must match distinct product units.", nameof(productUnitIds));
        }

        return Array.AsReadOnly(ids.Select((id, index) =>
            new SerialNetAmount(id, IncrementalShare(lineNet, 100m, soldQuantity, index, 1))).ToArray());
    }

    public static decimal DeliveryFeeRefund(decimal originalFee, bool requested, bool alreadyRefunded, string? reason)
    {
        SalesMoney.Amount(originalFee, nameof(originalFee));

        if (!requested)
        {
            return 0m;
        }

        if (originalFee == 0m || alreadyRefunded || string.IsNullOrWhiteSpace(reason))
        {
            throw new InvalidOperationException("A delivery refund requires an outstanding fee and a reason.");
        }

        return originalFee;
    }

    private static decimal IncrementalShare(decimal total, decimal scale, int count, int previous, int quantity)
    {
        var units = new BigInteger(total * scale);
        BigInteger current = CumulativeShare(units, count, previous + quantity);
        BigInteger prior = CumulativeShare(units, count, previous);

        return (decimal)(current - prior) / scale;
    }

    private static BigInteger CumulativeShare(BigInteger units, int count, int quantity)
    {
        // Work in integer minor units so exact midpoints stay exact even for large amounts.
        BigInteger share = BigInteger.DivRem(units * quantity, count, out BigInteger remainder);
        return remainder * 2 >= count ? share + BigInteger.One : share;
    }
}
