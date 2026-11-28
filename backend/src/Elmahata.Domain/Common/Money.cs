namespace Elmahata.Domain.Common;

/// <summary>
/// The single place where monetary values are rounded.
/// Midpoints are rounded away from zero, so sales and returns stay symmetric.
/// </summary>
public static class Money
{
    private const int AmountDecimals = 2;
    private const int PreciseDecimals = 4;
    private const decimal OneHundred = 100m;

    /// <summary>Rounds a monetary amount to the precision stored in the database.</summary>
    public static decimal Round2(decimal value) =>
        Math.Round(value, AmountDecimals, MidpointRounding.AwayFromZero);

    /// <summary>Rounds an intermediate value (unit costs, ratios) that needs more precision.</summary>
    public static decimal Round4(decimal value) =>
        Math.Round(value, PreciseDecimals, MidpointRounding.AwayFromZero);

    /// <summary>Returns <paramref name="percent"/> percent of <paramref name="amount"/>.</summary>
    public static decimal Percentage(decimal amount, decimal percent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(percent);

        return Round2(amount * percent / OneHundred);
    }

    /// <summary>Returns the amount after taking off a discount between 0 and 100 percent.</summary>
    public static decimal ApplyDiscount(decimal amount, decimal percent)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThan(percent, OneHundred);

        return Round2(amount - Percentage(amount, percent));
    }
}
