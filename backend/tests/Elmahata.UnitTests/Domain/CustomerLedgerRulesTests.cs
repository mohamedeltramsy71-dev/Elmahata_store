using Elmahata.Domain.Customers;
using Elmahata.Domain.Sales;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class CustomerLedgerRulesTests
{
    [Fact]
    public void Split_tender_creates_only_the_remaining_debt()
    {
        var result = SaleSettlement.CalculateInvoice(1000m, [300m, 200m], true, false);
        result.ShouldBe(new InvoiceSettlement(500m, 0m, 0m, 500m));

        decimal balance = CustomerLedgerRules.SignedAmount(CustomerEntryKind.Sale, 1000m);
        balance = CustomerLedgerRules.NextBalance(balance, CustomerLedgerRules.SignedAmount(CustomerEntryKind.Receipt, 300m));
        balance = CustomerLedgerRules.NextBalance(balance, CustomerLedgerRules.SignedAmount(CustomerEntryKind.Receipt, 200m));

        balance.ShouldBe(result.Due);
        CustomerLedgerRules.MaximumCollection(balance).ShouldBe(500m);
        CustomerLedgerRules.NextBalance(balance, -500m).ShouldBe(0m);
        CustomerLedgerRules.Reverse(-500m).ShouldBe(500m);
    }

    [Fact]
    public void Anonymous_sale_requires_full_settlement_and_cannot_be_delivered()
    {
        SaleSettlement.CalculateInvoice(100m, [100m], false, false).Due.ShouldBe(0m);
        Should.Throw<InvalidOperationException>(() => SaleSettlement.CalculateInvoice(100m, [50m], false, false));
        Should.Throw<InvalidOperationException>(() => SaleSettlement.CalculateInvoice(100m, [100m], false, true));
        Should.Throw<ArgumentOutOfRangeException>(() => SaleSettlement.CalculateInvoice(100m, [101m], true, false));
    }

    [Fact]
    public void Account_credit_requires_a_sufficient_credit_balance()
    {
        SaleSettlement.CalculateInvoice(100m, [30m], true, false, accountCreditToUse: 40m, accountBalanceBeforeSale: -40m)
            .ShouldBe(new InvoiceSettlement(30m, 0m, 40m, 30m));
        Should.Throw<InvalidOperationException>(() =>
            SaleSettlement.CalculateInvoice(100m, [30m], true, false, accountCreditToUse: 40m, accountBalanceBeforeSale: -39m));
    }

    [Fact]
    public void A_return_offsets_debt_and_limits_a_cash_refund_to_its_own_credit()
    {
        decimal returnEntry = CustomerLedgerRules.SignedAmount(CustomerEntryKind.Return, 200m);
        decimal balance = CustomerLedgerRules.NextBalance(50m, returnEntry);

        balance.ShouldBe(-150m);
        CustomerLedgerRules.MaximumCollection(balance).ShouldBe(0m);
        CustomerLedgerRules.MaximumReturnRefund(200m, 0m, balance).ShouldBe(150m);
        CustomerLedgerRules.MaximumReturnRefund(200m, 0m, -300m).ShouldBe(200m);
        CustomerLedgerRules.ValidateReturnRefund(200m, 0m, balance, 0m);
        Should.Throw<InvalidOperationException>(() => CustomerLedgerRules.ValidateReturnRefund(200m, 0m, balance, 151m));
        CustomerLedgerRules.NextBalance(balance, CustomerLedgerRules.SignedAmount(CustomerEntryKind.Refund, 150m))
            .ShouldBe(0m);
    }

    [Fact]
    public void Exchange_offsets_the_common_value_and_only_the_difference_changes_hands()
    {
        SaleSettlement.CalculateExchange(200m, 250m).ShouldBe(new ExchangeSettlement(200m, 50m, CustomerPaymentDirection.Receipt));
        SaleSettlement.CalculateExchange(200m, 180m).ShouldBe(new ExchangeSettlement(180m, 20m, CustomerPaymentDirection.Refund));
        SaleSettlement.CalculateExchange(200m, 200m).ShouldBe(new ExchangeSettlement(200m, 0m, null));

        SaleSettlement.CalculateInvoice(250m, [50m], false, false, exchangeOffset: 200m).Due.ShouldBe(0m);
        CustomerLedgerRules.ValidateReturnRefund(200m, 180m, null, 20m);
        Should.Throw<InvalidOperationException>(() => CustomerLedgerRules.ValidateReturnRefund(200m, 180m, null, 0m));
    }

    [Fact]
    public void Payment_purpose_requires_the_matching_source_and_direction()
    {
        CustomerPaymentRules.Validate(new CustomerPayment
        {
            PaymentMethodId = 1,
            Amount = 50m,
            Purpose = CustomerPaymentPurpose.ExchangeDifference,
            Direction = CustomerPaymentDirection.Receipt,
            ExchangeId = 3,
            InvoiceId = 5,
        });

        Should.Throw<ArgumentException>(() => CustomerPaymentRules.Validate(new CustomerPayment
        {
            PaymentMethodId = 1,
            Amount = 50m,
            Purpose = CustomerPaymentPurpose.ExchangeDifference,
            Direction = CustomerPaymentDirection.Refund,
            ExchangeId = 3,
            InvoiceId = 5,
        }));

        Should.Throw<ArgumentException>(() => CustomerPaymentRules.Validate(new CustomerPayment
        {
            PaymentMethodId = 1,
            Amount = 50m,
            Purpose = CustomerPaymentPurpose.Reversal,
            Direction = CustomerPaymentDirection.Refund,
            ReversalOfPaymentId = 3,
        }));
    }
}
