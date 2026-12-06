using Elmahata.Application.Stock;
using Shouldly;

namespace Elmahata.UnitTests.Stock;

public class StockLockOrderTests
{
    [Fact]
    public void Rows_are_ordered_by_variant_then_branch_then_kind()
    {
        var sorted = StockLockOrder.Sort(new[]
        {
            StockLockTarget.BranchCost(2, 1),
            StockLockTarget.Storage(1, 2),
            StockLockTarget.Goods(1, 2),
            StockLockTarget.Goods(1, 1),
            StockLockTarget.Storage(2, 1),
            StockLockTarget.Goods(2, 1),
        });

        sorted.ShouldBe(new[]
        {
            StockLockTarget.Goods(1, 1),
            StockLockTarget.Goods(1, 2),
            StockLockTarget.Storage(1, 2),
            StockLockTarget.Goods(2, 1),
            StockLockTarget.Storage(2, 1),
            StockLockTarget.BranchCost(2, 1),
        });
    }

    [Fact]
    public void The_cost_of_the_company_comes_last_whatever_its_variant()
    {
        var sorted = StockLockOrder.Sort(new[]
        {
            StockLockTarget.CompanyCost(1),
            StockLockTarget.Goods(9, 1),
            StockLockTarget.CompanyCost(9),
            StockLockTarget.BranchCost(5, 3),
        });

        sorted.ShouldBe(new[]
        {
            StockLockTarget.BranchCost(5, 3),
            StockLockTarget.Goods(9, 1),
            StockLockTarget.CompanyCost(1),
            StockLockTarget.CompanyCost(9),
        });
    }

    [Fact]
    public void The_same_order_comes_from_any_input_order_and_repeated_rows_count_once()
    {
        var targets = new[]
        {
            StockLockTarget.Goods(3, 2),
            StockLockTarget.Storage(1, 1),
            StockLockTarget.CompanyCost(3),
            StockLockTarget.Goods(3, 2),
        };

        var forward = StockLockOrder.Sort(targets);
        var backward = StockLockOrder.Sort(targets.Reverse());

        forward.Count.ShouldBe(3);
        backward.ShouldBe(forward);
    }

    [Fact]
    public void A_row_that_does_not_make_sense_is_refused()
    {
        Should.Throw<ArgumentException>(() => StockLockOrder.Sort([new StockLockTarget(0, 1, StockRowKind.Goods)]));
        Should.Throw<ArgumentException>(() => StockLockOrder.Sort([new StockLockTarget(1, 0, StockRowKind.Goods)]));
        Should.Throw<ArgumentException>(() => StockLockOrder.Sort([new StockLockTarget(1, 2, StockRowKind.CompanyCost)]));
        Should.Throw<ArgumentException>(() => StockLockOrder.Sort([new StockLockTarget(1, 1, (StockRowKind)9)]));
    }

    [Fact]
    public void Nothing_to_lock_is_fine()
    {
        StockLockOrder.Sort([]).ShouldBeEmpty();
    }
}
