using Elmahata.Domain.Inventory;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class WeightedAverageCostTests
{
    [Fact]
    public void Receipt_is_averaged_with_the_current_stock()
    {
        WeightedAverageCost.AfterReceipt(10, 50m, 10, 70m).ShouldBe(60m);
    }

    [Fact]
    public void Average_is_rounded_to_four_decimals()
    {
        WeightedAverageCost.AfterReceipt(1, 10m, 2, 11m).ShouldBe(10.6667m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void Without_stock_the_average_is_the_incoming_cost(int currentQuantity)
    {
        WeightedAverageCost.AfterReceipt(currentQuantity, 50m, 5, 70m).ShouldBe(70m);
    }

    [Theory]
    [InlineData(0, 10)]
    [InlineData(-1, 10)]
    [InlineData(1, -10)]
    public void Impossible_receipt_is_rejected(int quantity, int cost)
    {
        Should.Throw<ArgumentOutOfRangeException>(
            () => WeightedAverageCost.AfterReceipt(10, 50m, quantity, cost));
    }

    [Fact]
    public void Company_average_is_weighted_by_the_stock_of_each_branch()
    {
        WeightedAverageCost.ForCompany([(30, 50m), (10, 70m)]).ShouldBe(55m);
    }

    [Fact]
    public void Branch_without_stock_does_not_count()
    {
        WeightedAverageCost.ForCompany([(10, 50m), (0, 90m), (-5, 90m)]).ShouldBe(50m);
    }

    [Fact]
    public void Company_without_stock_has_no_new_average()
    {
        WeightedAverageCost.ForCompany([(0, 50m), (-2, 70m)]).ShouldBeNull();
        WeightedAverageCost.ForCompany([]).ShouldBeNull();
    }
}
