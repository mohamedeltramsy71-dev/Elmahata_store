using Elmahata.Domain.Shipping;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class ShippingAmountsTests
{
    [Theory]
    [InlineData(0, 1060, 1000)]
    [InlineData(60, 1000, 940)]
    [InlineData(300, 760, 700)]
    [InlineData(1060, 0, -60)]
    public void Plan_examples_show_exact_cod_and_carrier_balance(int paid, int cod, int carrierBalance)
    {
        var amounts = new ShippingAmounts(1000m, 60m, paid);
        var delivered = amounts.ConfirmDelivery(cod);

        amounts.Total.ShouldBe(1060m);
        amounts.PaidAtDispatch.ShouldBe(paid);
        amounts.CodExpected.ShouldBe(cod);
        amounts.CustomerCodAssignment.ShouldBe(-cod);
        delivered.CodCollected.ShouldBe(cod);
        delivered.CarrierFee.ShouldBe(60m);
        delivered.CarrierBalance.ShouldBe(carrierBalance);
    }

    [Fact]
    public void Applied_credit_reduces_COD_separately_from_the_prepayment()
    {
        var amounts = new ShippingAmounts(1000m, 60m, 300m, creditOffset: 60m);

        amounts.PaidAtDispatch.ShouldBe(300m);
        amounts.CreditOffset.ShouldBe(60m);
        amounts.CodExpected.ShouldBe(700m);
        (-60m + amounts.Total - amounts.PaidAtDispatch + amounts.CustomerCodAssignment).ShouldBe(0m);
    }

    [Fact]
    public void COD_assignment_leaves_preexisting_customer_debt_intact()
    {
        var amounts = new ShippingAmounts(1000m, 60m, 300m);
        var balance = 200m + amounts.Total - amounts.PaidAtDispatch + amounts.CustomerCodAssignment;

        balance.ShouldBe(200m);
        amounts.ConfirmDelivery(760m).CarrierBalance.ShouldBe(700m);
    }

    [Theory]
    [InlineData(RefusalLossBearer.Store, 0, -60)]
    [InlineData(RefusalLossBearer.Customer, 85, 25)]
    public void Refusal_credits_the_original_goods_and_fee_then_applies_the_loss_decision(
        RefusalLossBearer lossBearer, int customerCharge, int endingBalance)
    {
        var amounts = new ShippingAmounts(1000m, 60m, 60m);
        var costs = new RefusalCosts(60m, 25m);
        var correction = amounts.CorrectRefusal(costs, lossBearer);

        costs.CarrierOutboundEntry.ShouldBe(-60m);
        costs.CarrierReturnEntry.ShouldBe(-25m);
        correction.CodReleased.ShouldBe(1000m);
        correction.GoodsRefund.ShouldBe(1000m);
        correction.DeliveryFeeRefund.ShouldBe(60m);
        correction.CustomerRefusalCharge.ShouldBe(customerCharge);
        correction.CustomerLedgerEffect.ShouldBe(endingBalance);
    }

    [Fact]
    public void Refusal_with_a_free_return_uses_the_actual_outbound_cost()
    {
        var amounts = new ShippingAmounts(1000m, 60m, 300m);
        var costs = new RefusalCosts(85m, 0m);
        var correction = amounts.CorrectRefusal(costs, RefusalLossBearer.Customer);

        costs.CarrierOutboundEntry.ShouldBe(-85m);
        costs.CarrierReturnEntry.ShouldBe(0m);
        correction.CodReleased.ShouldBe(760m);
        correction.CustomerLedgerEffect.ShouldBe(-215m);
        (200m + correction.CustomerLedgerEffect).ShouldBe(-15m);
    }

    [Fact]
    public void Delivery_rejects_a_one_piastre_difference_either_way()
    {
        var amounts = new ShippingAmounts(1000m, 60m, 300m);
        Should.Throw<InvalidOperationException>(() => amounts.ConfirmDelivery(759.99m));
        Should.Throw<InvalidOperationException>(() => amounts.ConfirmDelivery(760.01m));
    }

    [Fact]
    public void Amounts_must_fit_the_invoice_and_use_database_precision()
    {
        Should.Throw<InvalidOperationException>(() => new ShippingAmounts(1000m, 60m, 1060m, 0.01m));
        Should.Throw<ArgumentOutOfRangeException>(() => new ShippingAmounts(1000m, 60.001m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => new ShippingAmounts(-0.01m, 60m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => new ShippingAmounts(9_999_999_999_999_999.99m, 0.01m, 0m));
        Should.Throw<ArgumentOutOfRangeException>(() => new RefusalCosts(0m, -0.01m));
        Should.Throw<ArgumentOutOfRangeException>(() => new RefusalCosts(0m, 0.001m));
        Should.Throw<ArgumentOutOfRangeException>(() => new RefusalCosts(9_999_999_999_999_999.99m, 0.01m));
        Should.Throw<ArgumentOutOfRangeException>(() =>
            new ShippingAmounts(0m, 0m, 0m).CorrectRefusal(new RefusalCosts(0m, 0m), (RefusalLossBearer)0));
    }
}
