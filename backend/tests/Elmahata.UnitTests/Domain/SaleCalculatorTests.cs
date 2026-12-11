using Elmahata.Domain.Sales;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class SaleCalculatorTests
{
    [Fact]
    public void Discount_is_based_on_the_charged_goods_price_and_excludes_delivery()
    {
        var result = SaleCalculator.Calculate(
            [new(1, 2, 30m, 25m, 20m), new(2, 1, 50m, 50m, 50m)],
            10m, SaleDiscountMode.Percentage, 15m);

        result.GrossGoods.ShouldBe(110m);
        result.LineDiscountTotal.ShouldBe(10m);
        result.InvoiceDiscountTotal.ShouldBe(10m);
        result.GoodsNet.ShouldBe(90m);
        result.Total.ShouldBe(105m);
        result.Lines.Sum(line => line.NetAmount).ShouldBe(result.GoodsNet);
        result.Lines[0].IsBelowMinimum.ShouldBeFalse();
        result.Lines[1].IsBelowMinimum.ShouldBeTrue();
    }

    [Fact]
    public void Largest_remainder_wins_before_the_line_number_tiebreaker()
    {
        var result = SaleCalculator.Calculate(
            [new(3, 1, 2m, 2m, 0m), new(2, 1, 1m, 1m, 0m), new(1, 1, 1m, 1m, 0m)], 0.03m);

        result.Lines.Select(line => line.AllocatedInvoiceDiscount).ShouldBe([0.01m, 0.01m, 0.01m]);

        var tied = SaleCalculator.Calculate(
            [new(3, 1, 1m, 1m, 0m), new(1, 1, 1m, 1m, 0m), new(2, 1, 1m, 1m, 0m)], 0.01m);

        tied.Lines.Select(line => line.LineNo).ShouldBe([1, 2, 3]);
        tied.Lines.Select(line => line.AllocatedInvoiceDiscount).ShouldBe([0.01m, 0m, 0m]);
    }

    [Fact]
    public void Minimum_is_compared_to_the_line_total_without_rounding_a_unit_price()
    {
        var result = SaleCalculator.Calculate([new(1, 3, 1m, 1m, 1m)], 0.01m);

        result.Lines.Single().IsBelowMinimum.ShouldBeTrue();
    }

    [Fact]
    public void Full_discount_does_not_reduce_delivery_and_excludes_a_free_line()
    {
        var result = SaleCalculator.Calculate([new(1, 1, 1m, 0m, 0m), new(2, 1, 1m, 1m, 0m)], 1m,
            deliveryFee: 5m);

        result.Lines.Select(line => line.AllocatedInvoiceDiscount).ShouldBe([0m, 1m]);
        result.Total.ShouldBe(5m);
    }

    [Fact]
    public void Rejects_nonzero_discount_on_zero_base()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            SaleCalculator.Calculate([new(1, 1, 0m, 0m, 0m)], 10m, SaleDiscountMode.Percentage));
    }

    [Fact]
    public void Rejects_duplicate_lines_and_discounts_that_exceed_the_base()
    {
        Should.Throw<ArgumentException>(() =>
            SaleCalculator.Calculate([new(1, 1, 1m, 1m, 0m), new(1, 1, 1m, 1m, 0m)]));
        Should.Throw<ArgumentOutOfRangeException>(() =>
            SaleCalculator.Calculate([new(1, 1, 1m, 1m, 0m)], 1.01m));
    }

    [Fact]
    public void Large_amounts_keep_exact_discount_remainders()
    {
        var result = SaleCalculator.Calculate(
            [new(1, 1, 4_999_999_999_999_999.99m, 4_999_999_999_999_999.99m, 0m),
             new(2, 1, 5_000_000_000_000_000m, 5_000_000_000_000_000m, 0m)],
            4_999_999_999_999_999.99m);

        result.Lines.Select(line => line.AllocatedInvoiceDiscount)
            .ShouldBe([2_499_999_999_999_999.99m, 2_500_000_000_000_000m]);
        result.Lines.Sum(line => line.NetAmount).ShouldBe(result.GoodsNet);
    }
}
