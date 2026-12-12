using Elmahata.Domain.Finance;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class PayrollRulesTests
{
    private static readonly DateTime End = new(2026, 2, 28, 22, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(2024, 2, 31, 29)]
    [InlineData(2026, 2, 31, 28)]
    [InlineData(2026, 4, 31, 30)]
    [InlineData(2026, 5, 15, 15)]
    public void Due_day_is_capped_at_month_end(int year, int month, int day, int expected)
    {
        PayrollRules.DueDate(new(year, month, 1), day).ShouldBe(new DateOnly(year, month, expected));
    }

    [Fact]
    public void Invalid_salary_terms_are_rejected()
    {
        Should.Throw<ArgumentException>(() => PayrollRules.DueDate(new(2026, 1, 2), 10));
        Should.Throw<ArgumentOutOfRangeException>(() => PayrollRules.DueDate(new(2026, 1, 1), 32));
        Should.Throw<ArgumentOutOfRangeException>(() => PayrollRules.DueDate(new(2026, 1, 1), 0));
        Should.Throw<ArgumentOutOfRangeException>(() => PayrollRules.Allocate(1, 0, End, []));
    }

    [Fact]
    public void Oversized_advance_carries_forward_without_double_expensing()
    {
        var advance = new OutstandingAdvance(10, 1, End.AddDays(-3), 7500);
        var first = PayrollRules.Allocate(1, 6000, End, [advance]);
        first.NetPayable.ShouldBe(0m);
        first.EligibleDebtRemaining.ShouldBe(1500m);
        Should.Throw<ArgumentOutOfRangeException>(() => first.AfterPayment(0, 0.01m));
        var second = PayrollRules.Allocate(1, 6000, End.AddMonths(1),
            [advance with { Outstanding = first.Allocations.Single().Remaining }]);
        second.Allocations.Single().AdvanceId.ShouldBe(10L);
        second.NetPayable.ShouldBe(4500m);
        second.AfterPayment(0, 2000).ShouldBe(2500m);
        second.AfterPayment(2000, 2500).ShouldBe(0m);
        Should.Throw<ArgumentOutOfRangeException>(() => second.AfterPayment(2000, 2500.01m));
        Should.Throw<ArgumentOutOfRangeException>(() => second.AfterPayment(0, 0));
        (first.Gross + second.Gross).ShouldBe(12000m);
        (advance.Outstanding + first.NetPayable + second.NetPayable).ShouldBe(12000m);
    }

    [Fact]
    public void Advances_use_timestamp_then_id_and_exclude_the_next_day()
    {
        var result = PayrollRules.Allocate(1, 10.01m, End,
        [
            new(1, 1, End, 200),
            new(3, 1, End.AddTicks(-1), 10),
            new(2, 1, End.AddTicks(-1), 1),
            new(9, 1, End.AddDays(-1), 10),
        ]);
        result.Allocations.Select(a => a.AdvanceId).ToArray().ShouldBe(new long[] { 9, 2, 3 });
        result.Allocations[1].Deducted.ShouldBe(0.01m);
        result.Allocations[2].Deducted.ShouldBe(0m);
        result.EligibleDebtRemaining.ShouldBe(10.99m);
    }

    [Fact]
    public void Duplicate_or_foreign_advances_are_rejected()
    {
        var a = new OutstandingAdvance(1, 1, End.AddHours(-1), 100);
        Should.Throw<ArgumentException>(() => PayrollRules.Allocate(1, 10, End, [a, a]));
        Should.Throw<ArgumentException>(() => PayrollRules.Allocate(2, 10, End, [a]));
        Should.Throw<ArgumentException>(() => PayrollRules.Allocate(1, 10, DateTime.SpecifyKind(End, DateTimeKind.Unspecified), [a]));
    }

    [Fact]
    public void Profit_uses_net_merchandise_and_signed_expenses()
    {
        var report = ProfitRules.Calculate(10000, 6500, 1200, false);
        report.GrossProfit.ShouldBe(3500m);
        report.NetProfit.ShouldBe(2300m);
        report.MarginPercent.ShouldBe(23m);
        ProfitRules.Calculate(100, 50, -5, false).NetProfit.ShouldBe(55m);
    }

    [Fact]
    public void Unknown_cost_preserves_the_known_part_without_inventing_profit()
    {
        var report = ProfitRules.Calculate(10000, 6500.1234m, 1200, true);
        report.KnownCost.ShouldBe(6500.1234m);
        report.GrossProfit.ShouldBeNull();
        report.NetProfit.ShouldBeNull();
        report.MarginPercent.ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Nonpositive_sales_hide_only_the_percentage(int sales)
    {
        var report = ProfitRules.Calculate(sales, 0, 20, false);
        report.NetProfit.ShouldBe(sales - 20m);
        report.MarginPercent.ShouldBeNull();
    }
}
