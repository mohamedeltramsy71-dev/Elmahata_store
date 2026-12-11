using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Suppliers;
using Shouldly;
using Xunit;

namespace Elmahata.UnitTests.Domain;

public class PurchasingRulesTests
{
    [Fact]
    public void LineTotal_rounds_away_from_zero_to_two_decimals()
    {
        PurchaseCalculator.LineTotal(3, 10.335m).ShouldBe(31.01m);
    }

    [Fact]
    public void InvoiceTotal_sums_all_line_totals()
    {
        PurchaseCalculator.InvoiceTotal([100.50m, 49.50m, 0.25m]).ShouldBe(150.25m);
    }

    [Fact]
    public void ReturnableQuantity_returns_remaining_units()
    {
        PurchaseCalculator.ReturnableQuantity(10, 3).ShouldBe(7);
        PurchaseCalculator.ReturnableQuantity(10, 10).ShouldBe(0);
    }

    [Fact]
    public void ReturnableQuantity_rejects_returned_exceeding_purchased()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => PurchaseCalculator.ReturnableQuantity(5, 6));
    }

    [Theory]
    [InlineData(SupplierEntryType.PurchaseInvoice, 500, 500)]
    [InlineData(SupplierEntryType.Refund, 100, 100)]
    [InlineData(SupplierEntryType.PaymentVoid, 200, 200)]
    [InlineData(SupplierEntryType.PurchaseReturn, 150, -150)]
    [InlineData(SupplierEntryType.Payment, 300, -300)]
    [InlineData(SupplierEntryType.InvoiceCancellation, 500, -500)]
    [InlineData(SupplierEntryType.OpeningBalance, -75, -75)]
    [InlineData(SupplierEntryType.Adjustment, 25, 25)]
    public void SignedAmount_applies_expected_sign(SupplierEntryType type, decimal input, decimal expected)
    {
        SupplierLedgerRules.SignedAmount(type, input).ShouldBe(expected);
    }

    [Fact]
    public void SignedAmount_rejects_zero()
    {
        Should.Throw<ArgumentOutOfRangeException>(() =>
            SupplierLedgerRules.SignedAmount(SupplierEntryType.Adjustment, 0m));
    }

    [Fact]
    public void NextBalance_computes_running_balance()
    {
        decimal balance = 0m;
        balance = SupplierLedgerRules.NextBalance(balance, SupplierLedgerRules.SignedAmount(SupplierEntryType.PurchaseInvoice, 1000m));
        balance = SupplierLedgerRules.NextBalance(balance, SupplierLedgerRules.SignedAmount(SupplierEntryType.Payment, 1200m));
        balance.ShouldBe(-200m);
    }
}
