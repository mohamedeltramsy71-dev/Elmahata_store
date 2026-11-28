using Elmahata.Domain.Common;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class MoneyTests
{
    public static TheoryData<decimal, decimal> Round2Cases => new()
    {
        { 0m, 0m },
        { 0.004m, 0m },
        { 0.005m, 0.01m },
        { -0.004m, 0m },
        { -0.005m, -0.01m },
        { 2.345m, 2.35m },
        { -2.345m, -2.35m },
        { 1.00499999m, 1.00m },
    };

    public static TheoryData<decimal, decimal> Round4Cases => new()
    {
        { 0.00004m, 0m },
        { 0.00005m, 0.0001m },
        { -0.00005m, -0.0001m },
        { 1.23445m, 1.2345m },
        { 1.23454999m, 1.2345m },
    };

    public static TheoryData<decimal, decimal, decimal> PercentageCases => new()
    {
        { 200m, 15m, 30m },
        { 100m, 0m, 0m },
        { 100m, 150m, 150m },
        { 0.10m, 5m, 0.01m },
        { -0.10m, 5m, -0.01m },
    };

    public static TheoryData<decimal, decimal, decimal> DiscountCases => new()
    {
        { 200m, 15m, 170m },
        { 200m, 0m, 200m },
        { 99.99m, 100m, 0m },
        { 33.33m, 10m, 30.00m },
        { 0.10m, 5m, 0.09m },
        { -0.10m, 5m, -0.09m },
    };

    [Theory]
    [MemberData(nameof(Round2Cases))]
    public void Round2_rounds_midpoints_away_from_zero(decimal value, decimal expected)
    {
        Money.Round2(value).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(Round4Cases))]
    public void Round4_rounds_midpoints_away_from_zero(decimal value, decimal expected)
    {
        Money.Round4(value).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(PercentageCases))]
    public void Percentage_returns_rounded_part(decimal amount, decimal percent, decimal expected)
    {
        Money.Percentage(amount, percent).ShouldBe(expected);
    }

    [Theory]
    [MemberData(nameof(DiscountCases))]
    public void ApplyDiscount_returns_amount_after_discount(decimal amount, decimal percent, decimal expected)
    {
        Money.ApplyDiscount(amount, percent).ShouldBe(expected);
    }

    [Fact]
    public void Percentage_rejects_negative_percent()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Money.Percentage(100m, -1m));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(101)]
    public void ApplyDiscount_rejects_percent_outside_range(int percent)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Money.ApplyDiscount(100m, percent));
    }
}
