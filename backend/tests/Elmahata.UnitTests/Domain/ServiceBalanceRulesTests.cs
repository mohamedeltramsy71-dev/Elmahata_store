using Elmahata.Domain.ServiceProviders;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class ServiceBalanceRulesTests
{
    private static readonly DateOnly Start = new(2026, 12, 19);

    [Fact]
    public void Plan_example_calculates_each_machine_and_carries_its_own_reading_forward()
    {
        var firstTopUps = ServiceBalanceRules.RecordTopUp(300m) + ServiceBalanceRules.RecordTopUp(200m);
        var first = ServiceBalanceRules.PreviewDay(Start, Start, Start, 1000m, firstTopUps).Close(400m, Start);
        var second = ServiceBalanceRules.PreviewDay(Start, Start, Start, 250m, 50m).Close(100m, Start);

        first.ConsumedAmount.ShouldBe(1100m);
        second.ConsumedAmount.ShouldBe(200m);
        (first.ConsumedAmount + second.ConsumedAmount).ShouldBe(1300m);
        first.Status.ShouldBe(ServiceDayStatus.Closed);

        var next = Start.AddDays(1);
        ServiceBalanceRules.PreviewDay(next, next, Start, 1000m, 0m, first).OpeningBalance.ShouldBe(400m);
        ServiceBalanceRules.PreviewDay(next, next, Start, 250m, 0m, second).OpeningBalance.ShouldBe(100m);
    }

    [Fact]
    public void Top_ups_are_visible_while_the_opening_is_missing_and_closure_must_wait()
    {
        var first = new ServiceDayBalance(Start, 0m, 0m).Close(0m, Start);
        var today = Start.AddDays(2);
        var preview = ServiceBalanceRules.PreviewDay(today, today, Start, 0m, 150m, first);
        preview.Status.ShouldBe(ServiceDayStatus.AwaitingPriorClose);
        preview.NetTopUps.ShouldBe(150m);
        preview.AvailableBeforeUsage.ShouldBeNull();
        Should.Throw<InvalidOperationException>(() => preview.Close(0m, today));

        var yesterday = Start.AddDays(1);
        var next = ServiceBalanceRules.PreviewDay(yesterday, today, Start, 0m, 0m, first);
        next.Status.ShouldBe(ServiceDayStatus.Open);
        next.OpeningBalance.ShouldBe(0m);
        Should.Throw<InvalidOperationException>(() => next.Close(0m, Start));
        next.Close(0m, yesterday).ConsumedAmount.ShouldBe(0m);
    }

    [Fact]
    public void Dates_outside_the_active_period_are_rejected_and_retirement_day_is_included()
    {
        var next = Start.AddDays(1);
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.PreviewDay(Start.AddDays(-1), Start, Start, 0m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.PreviewDay(next, Start, Start, 0m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.PreviewDay(next, next, Start, 0m, 0m, retiredOn: Start));
        ServiceBalanceRules.PreviewDay(Start, next, Start, 0m, 0m, retiredOn: Start).Close(0m, Start)
            .ConsumedAmount.ShouldBe(0m);
    }

    [Fact]
    public void Zero_unchanged_and_full_usage_readings_are_all_valid()
    {
        var balance = new ServiceDayBalance(Start, 100m, 0m);
        balance.Close(100m, Start).ConsumedAmount.ShouldBe(0m);
        balance.Close(0m, Start).ConsumedAmount.ShouldBe(100m);
        balance.Close(99.99m, Start).ConsumedAmount.ShouldBe(0.01m);
    }

    [Fact]
    public void Amounts_reject_excess_fractional_precision_negative_values_and_overflow()
    {
        const decimal max = 9_999_999_999_999_999.99m;
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.RecordTopUp(0m));
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.RecordTopUp(0.001m));
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.RecordTopUp(max + 0.01m));
        Should.Throw<ArgumentOutOfRangeException>(() => new ServiceDayBalance(Start, -0.01m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => new ServiceDayBalance(Start, 0m, -0.01m));

        var balance = new ServiceDayBalance(Start, max, 0.01m);
        balance.AvailableBeforeUsage.ShouldBe(max + 0.01m);
        balance.Close(0.01m, Start).ConsumedAmount.ShouldBe(max);
        Should.Throw<ArgumentOutOfRangeException>(() => balance.Close(0m, Start));
        Should.Throw<ArgumentOutOfRangeException>(() => balance.Close(0.001m, Start));
        Should.Throw<ArgumentOutOfRangeException>(() => balance.Close(-0.01m, Start));
        Should.Throw<InvalidOperationException>(() => new ServiceDayBalance(Start, 1m, 0m).Close(1.01m, Start));
    }

    [Fact]
    public void Net_top_up_corrections_cover_reversal_replacement_and_missed_top_up()
    {
        const decimal max = 9_999_999_999_999_999.99m;
        ServiceBalanceRules.CorrectNetTopUps(50m, 50m, null).ShouldBe(0m);
        ServiceBalanceRules.CorrectNetTopUps(50m, 10m, 20m).ShouldBe(60m);
        ServiceBalanceRules.CorrectNetTopUps(50m, null, 0.01m).ShouldBe(50.01m);
        Should.Throw<ArgumentException>(() => ServiceBalanceRules.CorrectNetTopUps(50m, null, null));
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.CorrectNetTopUps(50m, 50.01m, null));
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.CorrectNetTopUps(50m, 50.01m, 100m));
        Should.Throw<ArgumentOutOfRangeException>(() => ServiceBalanceRules.CorrectNetTopUps(max, null, 0.01m));
    }

    [Fact]
    public void Changing_the_reading_recalculates_only_the_next_closed_day()
    {
        var day = new ServiceDayBalance(Start, 1000m, 500m).Close(400m, Start);
        var tomorrow = Start.AddDays(1);
        var next = new ServiceDayBalance(tomorrow, 400m, 100m).Close(200m, tomorrow);

        var correction = ServiceBalanceRules.CorrectClosedDay(day, 500m, 450m, next);
        correction.Day.ConsumedAmount.ShouldBe(1050m);
        correction.FollowingDay.ShouldNotBeNull();
        correction.FollowingDay.OpeningBalance.ShouldBe(450m);
        correction.FollowingDay.ConsumedAmount.ShouldBe(350m);
        correction.FollowingDay.ClosingBalance.ShouldBe(200m);
        day.ClosingBalance.ShouldBe(400m);
        next.OpeningBalance.ShouldBe(400m);

        Should.Throw<InvalidOperationException>(() => ServiceBalanceRules.CorrectClosedDay(day, 500m, 50m, next));
        day.ConsumedAmount.ShouldBe(1100m);
        next.ConsumedAmount.ShouldBe(300m);
    }

    [Fact]
    public void A_top_up_only_correction_does_not_recalculate_the_next_day()
    {
        var day = new ServiceDayBalance(Start, 1000m, 500m).Close(400m, Start);
        var tomorrow = Start.AddDays(1);
        var next = new ServiceDayBalance(tomorrow, 400m, 100m).Close(200m, tomorrow);
        var corrected = ServiceBalanceRules.CorrectClosedDay(day, 600m, 400m, next);
        corrected.Day.ConsumedAmount.ShouldBe(1200m);
        corrected.FollowingDay.ShouldBeNull();
    }

    [Fact]
    public void Compound_correction_checks_the_final_balance_and_retirement_reading()
    {
        var day = new ServiceDayBalance(Start, 100m, 50m).Close(140m, Start);
        var corrected = ServiceBalanceRules.CorrectClosedDay(day, 10m, 90m);
        corrected.Day.ConsumedAmount.ShouldBe(20m);
        corrected.FollowingDay.ShouldBeNull();
        Should.Throw<InvalidOperationException>(() => ServiceBalanceRules.CorrectClosedDay(day, 10m, 140m));
        Should.Throw<InvalidOperationException>(() => ServiceBalanceRules.CorrectClosedDay(day, 50m, 140m));

        var final = new ServiceDayBalance(Start, 100m, 0m).Close(0m, Start);
        Should.Throw<InvalidOperationException>(() => ServiceBalanceRules.CorrectClosedDay(final, 0m, 1m, retiredOn: Start));
        ServiceBalanceRules.CorrectClosedDay(final, 10m, 0m, retiredOn: Start).Day.ConsumedAmount.ShouldBe(110m);
    }
}
