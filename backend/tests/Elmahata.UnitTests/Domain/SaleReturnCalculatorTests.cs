using Elmahata.Domain.Sales;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class SaleReturnCalculatorTests
{
    [Fact]
    public void Repeated_returns_recover_the_original_amount_and_cost_exactly()
    {
        var first = SaleReturnCalculator.CalculateQuantityReturn(3, 0, 1, 100m, 50m);
        var second = SaleReturnCalculator.CalculateQuantityReturn(3, 1, 1, 100m, 50m);
        var last = SaleReturnCalculator.CalculateQuantityReturn(3, 2, 1, 100m, 50m);
        var combined = SaleReturnCalculator.CalculateQuantityReturn(3, 0, 2, 100m, 50m);

        first.ShouldBe(new SaleReturnAmounts(33.33m, 16.6667m));
        second.ShouldBe(new SaleReturnAmounts(33.34m, 16.6666m));
        last.ShouldBe(new SaleReturnAmounts(33.33m, 16.6667m));
        combined.ShouldBe(new SaleReturnAmounts(66.67m, 33.3333m));
    }

    [Fact]
    public void Serialized_shares_stay_with_the_original_sale_units()
    {
        var shares = SaleReturnCalculator.AllocateSerialNet(100m, 3, [30, 10, 20]);

        shares.ShouldBe([new SerialNetAmount(10, 33.33m), new(20, 33.34m), new(30, 33.33m)]);
    }

    [Fact]
    public void Rejects_excess_quantity_and_duplicate_serials()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            SaleReturnCalculator.CalculateQuantityReturn(3, 2, 2, 100m, 50m));
        Should.Throw<ArgumentException>(() => SaleReturnCalculator.AllocateSerialNet(100m, 2, [10, 10]));
    }

    [Fact]
    public void A_free_item_can_still_be_returned_at_its_original_cost()
    {
        SaleReturnCalculator.CalculateQuantityReturn(1, 0, 1, 0m, 9.9999m)
            .ShouldBe(new SaleReturnAmounts(0m, 9.9999m));
    }

    [Fact]
    public void A_delivery_fee_requires_an_explicit_request_and_a_reason_and_is_returned_once()
    {
        SaleReturnCalculator.DeliveryFeeRefund(25m, false, false, null).ShouldBe(0m);
        SaleReturnCalculator.DeliveryFeeRefund(25m, true, false, "Approved").ShouldBe(25m);
        Should.Throw<InvalidOperationException>(() => SaleReturnCalculator.DeliveryFeeRefund(25m, true, true, "Again"));
        Should.Throw<InvalidOperationException>(() => SaleReturnCalculator.DeliveryFeeRefund(25m, true, false, null));
    }
}
