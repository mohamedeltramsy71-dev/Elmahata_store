using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class CouponCalculatorTests
{
    [Fact]
    public void Applies_a_coupon_to_full_price_goods_by_default_and_to_charged_prices_when_allowed()
    {
        SalePriceLine[] lines = [new(1, 1, 300m, 220m, 100m), new(2, 1, 80m, 80m, 40m)];
        var coupon = new CouponDiscount(SaleDiscountMode.Percentage, 10m);

        var regular = CouponCalculator.Calculate(coupon, lines);
        regular.Status.ShouldBe(CouponPriceStatus.Applied);
        regular.Discount.ShouldBe(8m);
        regular.Lines.ShouldBe([new CouponLineDiscount(2, 8m)]);

        var combined = CouponCalculator.Calculate(coupon with { AllowOnDiscountedItems = true }, lines);
        combined.Status.ShouldBe(CouponPriceStatus.Applied);
        combined.Discount.ShouldBe(30m);
        combined.Lines.ShouldBe([new CouponLineDiscount(1, 22m), new CouponLineDiscount(2, 8m)]);
    }

    [Fact]
    public void Distributes_a_remaining_piastre_by_largest_remainder_then_line_number()
    {
        SalePriceLine[] goods = [new(9, 1, 1m, 1m, 0m), new(4, 1, 2m, 2m, 0m), new(2, 1, 1m, 1m, 0m)];

        var result = CouponCalculator.Calculate(new CouponDiscount(SaleDiscountMode.Amount, 0.02m), goods);
        result.Lines.ShouldBe([new CouponLineDiscount(2, 0.01m), new CouponLineDiscount(4, 0.01m)]);
    }

    [Fact]
    public void Rounds_percentage_then_caps_it_and_limits_fixed_discount_to_goods()
    {
        SalePriceLine[] line = [new(1, 1, 1.05m, 1.05m, 0m)];

        CouponCalculator.Calculate(new CouponDiscount(SaleDiscountMode.Percentage, 10m), line).Discount.ShouldBe(0.11m);
        CouponCalculator.Calculate(new CouponDiscount(SaleDiscountMode.Percentage, 10m, 0.10m), line).Discount.ShouldBe(0.10m);
        CouponCalculator.Calculate(new CouponDiscount(SaleDiscountMode.Amount, 10m), line).Discount.ShouldBe(1.05m);
    }

    [Fact]
    public void Rejects_the_entire_coupon_when_any_allocated_line_goes_below_minimum()
    {
        SalePriceLine[] lines = [new(1, 1, 3m, 3m, 2m), new(2, 3, 1m, 1m, 1m)];

        var result = CouponCalculator.Calculate(new CouponDiscount(SaleDiscountMode.Amount, 0.02m), lines);
        result.Status.ShouldBe(CouponPriceStatus.BelowMinimum);
        result.Discount.ShouldBe(0m);
        result.Lines.ShouldBeEmpty();
    }

    [Fact]
    public void Separates_no_eligible_goods_from_a_discount_that_rounds_to_zero()
    {
        var coupon = new CouponDiscount(SaleDiscountMode.Percentage, 1m);

        CouponCalculator.Calculate(coupon, [new(1, 1, 2m, 1m, 0m)]).Status.ShouldBe(CouponPriceStatus.NoEligibleGoods);
        CouponCalculator.Calculate(coupon, [new(1, 1, 0.01m, 0.01m, 0m)]).Status.ShouldBe(CouponPriceStatus.NoDiscount);
    }
}
