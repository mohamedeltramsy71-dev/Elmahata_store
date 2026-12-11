using Elmahata.Domain.Common;

namespace Elmahata.Domain.Sales;

internal static class SalesMoney
{
    private const decimal MaxAmount = 9_999_999_999_999_999.99m;
    private const decimal MaxCost = 99_999_999_999_999.9999m;

    internal static decimal Amount(decimal value, string name)
    {
        if (value < 0m || value > MaxAmount || value != Money.Round2(value))
        {
            throw new ArgumentOutOfRangeException(name, "Expected a nonnegative decimal(18,2) amount.");
        }

        return value;
    }

    internal static decimal Cost(decimal value, string name)
    {
        if (value < 0m || value > MaxCost || value != Money.Round4(value))
        {
            throw new ArgumentOutOfRangeException(name, "Expected a nonnegative decimal(18,4) cost.");
        }

        return value;
    }

    internal static decimal Balance(decimal value, string name)
    {
        Amount(decimal.Abs(value), name);

        return value;
    }
}
