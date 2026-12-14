using Elmahata.Domain.Shipping;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class CarrierSettlementRulesTests
{
    [Fact]
    public void Mixed_allocations_leave_only_the_unpaid_shipment_balance()
    {
        var plan = CarrierSettlementRules.Allocate([new(1, 700m, 700m), new(2, 400m, 200m), new(3, -60m, -60m)]);

        plan.NetAmount.ShouldBe(840m);
        plan.MovesMoney.ShouldBeTrue();
        plan.Allocations.Select(line => line.BalanceAfter).ShouldBe([0m, 200m, 0m]);
        plan.Allocations.Select(line => line.CarrierLedgerAmount).ShouldBe([-700m, -200m, 60m]);
    }

    [Fact]
    public void A_payment_to_the_carrier_reduces_what_the_store_owes()
    {
        var plan = CarrierSettlementRules.Allocate([new(1, -60m, -20m)]);

        plan.NetAmount.ShouldBe(-20m);
        plan.Allocations.Single().CarrierLedgerAmount.ShouldBe(20m);
        plan.Allocations.Single().BalanceAfter.ShouldBe(-40m);
    }

    [Fact]
    public void Offset_and_its_reversal_keep_allocations_with_zero_money_movement()
    {
        var plan = CarrierSettlementRules.Allocate([new(1, 60m, 60m), new(2, -60m, -60m)]);
        var reversed = CarrierSettlementRules.Reverse([new(11, 1, 60m, 0m), new(12, 2, -60m, 0m)]);

        plan.NetAmount.ShouldBe(0m);
        plan.MovesMoney.ShouldBeFalse();
        plan.Allocations.Count.ShouldBe(2);
        reversed.NetAmount.ShouldBe(0m);
        reversed.MovesMoney.ShouldBeFalse();
        reversed.Allocations.Select(line => line.BalanceAfter).ShouldBe([60m, -60m]);
        reversed.Allocations.Select(line => line.OriginalAllocationId).ShouldBe([11L, 12L]);
    }

    [Fact]
    public void An_exact_last_piastre_is_valid_and_overallocating_by_a_piastre_is_rejected()
    {
        CarrierSettlementRules.Allocate([new(1, 0.01m, 0.01m)]).Allocations.Single().BalanceAfter.ShouldBe(0m);
        CarrierSettlementRules.Allocate([new(1, -0.01m, -0.01m)]).Allocations.Single().BalanceAfter.ShouldBe(0m);
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Allocate([new(1, 100m, 100.01m)]));
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Allocate([new(1, -100m, -100.01m)]));
    }

    [Fact]
    public void Empty_duplicate_zero_wrong_sign_and_fractional_allocations_are_rejected()
    {
        Should.Throw<ArgumentException>(() => CarrierSettlementRules.Allocate([]));
        Should.Throw<ArgumentException>(() => CarrierSettlementRules.Allocate([new(1, 10m, 5m), new(1, 10m, 5m)]));
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Allocate([new(1, 10m, 0m)]));
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Allocate([new(1, 0m, 0.01m)]));
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Allocate([new(1, 10m, -5m)]));
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Allocate([new(1, -10m, 5m)]));
        Should.Throw<ArgumentOutOfRangeException>(() => CarrierSettlementRules.Allocate([new(1, 10m, 0.001m)]));
    }

    [Fact]
    public void Reversal_restores_the_original_allocations_from_current_balances()
    {
        CarrierReversalLine[] lines = [new(11, 1, 700m, 0m), new(12, 2, 200m, 200m), new(13, 3, -60m, 0m)];
        var result = CarrierSettlementRules.Reverse(lines, availableAccountBalance: 840m);

        result.NetAmount.ShouldBe(-840m);
        result.Allocations.Select(line => line.AppliedAmount).ShouldBe([-700m, -200m, 60m]);
        result.Allocations.Select(line => line.BalanceAfter).ShouldBe([700m, 400m, -60m]);
        result.Allocations.Select(line => line.OriginalAllocationId).ShouldBe([11L, 12L, 13L]);
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Reverse(lines, availableAccountBalance: 839.99m));
    }

    [Fact]
    public void Reversing_money_paid_to_the_carrier_is_a_receipt()
    {
        var result = CarrierSettlementRules.Reverse([new(11, 1, -20m, -40m)]);
        result.NetAmount.ShouldBe(20m);
        result.Allocations.Single().BalanceAfter.ShouldBe(-60m);
    }

    [Fact]
    public void Conflicting_or_duplicate_reversals_fail_as_a_whole()
    {
        CarrierReversalLine[] lines = [new(11, 1, 10m, 0m), new(12, 2, 20m, 0m, HasConflictingLaterSettlement: true)];
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Reverse(lines, 30m));
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Reverse([lines[0]], 10m, alreadyReversed: true));
        Should.Throw<InvalidOperationException>(() => CarrierSettlementRules.Reverse([lines[0]], 10m, originalIsReversal: true));
        Should.Throw<ArgumentException>(() => CarrierSettlementRules.Reverse([]));
        Should.Throw<ArgumentException>(() => CarrierSettlementRules.Reverse([new(11, 1, -5m, 0m), new(11, 2, -5m, 0m)]));
    }

    [Fact]
    public void Net_and_reopened_balances_must_fit_database_precision()
    {
        const decimal maximum = 9_999_999_999_999_999.99m;
        Should.Throw<ArgumentOutOfRangeException>(() =>
            CarrierSettlementRules.Allocate([new(1, maximum, maximum), new(2, 0.01m, 0.01m)]));
        Should.Throw<ArgumentOutOfRangeException>(() =>
            CarrierSettlementRules.Reverse([new(11, 1, 0.01m, maximum)], 0.01m));
    }
}
