using Elmahata.Domain.Customers;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class FinanceRulesTests
{
    private static PostingTarget Drawer(int id, decimal balance) =>
        new(new(id, 1, AccountKind.Drawer, balance, TerminalId: id), new(id + 10, 1, id, true));

    private static PostingTarget Wallet(decimal balance) =>
        new(new(3, 1, AccountKind.Wallet, balance, PaymentMethodId: 8, WalletKey: "A"));

    [Fact]
    public void Mixed_day_keeps_wallet_out_of_the_drawer_and_counts_the_opening_once()
    {
        var cash = FinanceRules.CustomerAmount(CustomerPaymentDirection.Receipt, 600);
        var supplier = FinanceRules.SupplierAmount(SupplierPaymentDirection.ToSupplier, 250);
        var wallet = Wallet(400);
        var transfer = FinanceRules.Transfer(Drawer(1, 1000 + cash + supplier - 50), wallet, 300, 5, wallet);
        transfer.Entries.Last().BalanceAfter.ShouldBe(695m);
        transfer.Entries.Sum(e => e.SignedAmount).ShouldBe(-5m);
        transfer.FeeExpense.ShouldBe(5m);
        var count = FinanceRules.CountDrawer(1000, [cash, supplier, -50, transfer.Entries[0].SignedAmount], 990);
        count.Expected.ShouldBe(1000m);
        count.Difference.ShouldBe(-10m);
        FinanceRules.CountDrawer(count.Actual, [], 990).Expected.ShouldBe(990m);
    }

    [Fact]
    public void Drawer_transfer_conserves_funds()
    {
        var result = FinanceRules.Transfer(Drawer(1, 200), Drawer(2, 10), 200);
        result.Entries[0].BalanceAfter.ShouldBe(0m);
        result.Entries[1].BalanceAfter.ShouldBe(210m);
        result.FeeExpense.ShouldBe(0m);
    }

    [Fact]
    public void Fee_is_part_of_the_source_funds_check()
    {
        var source = Drawer(1, 200);
        Should.Throw<InvalidOperationException>(() => FinanceRules.Transfer(source, Wallet(0), 200, 0.01m, source));
        source.Account.Balance.ShouldBe(200m);
        var target = Wallet(0);
        FinanceRules.Transfer(source, target, 200, 5, target).Entries.Last().BalanceAfter.ShouldBe(195m);
    }

    [Fact]
    public void Fee_recovery_is_explicit_and_cannot_repeat()
    {
        var source = Drawer(1, 205);
        var plan = FinanceRules.Transfer(source, Wallet(0), 200, 5, source);
        var back = FinanceRules.Reverse(plan, Wallet(200), Drawer(1, 0));
        back.Entries.Count.ShouldBe(2);
        back.FeeExpense.ShouldBe(0m);
        FinanceRules.RefundFee(plan, Drawer(1, 200), false).FeeExpense.ShouldBe(-5m);
        Should.Throw<InvalidOperationException>(() => FinanceRules.RefundFee(plan, source, true));
        Should.Throw<InvalidOperationException>(() => FinanceRules.Reverse(back, source));
        Should.Throw<InvalidOperationException>(() => FinanceRules.Reverse(plan, Wallet(200), Drawer(1, 0), Drawer(1, 0), feeAlreadyRefunded: true));
    }

    [Fact]
    public void Destination_can_return_principal_when_its_fee_was_recovered()
    {
        var wallet = Wallet(0);
        var plan = FinanceRules.Transfer(Drawer(1, 200), wallet, 200, 5, wallet);
        var now = Wallet(195);
        Should.Throw<InvalidOperationException>(() => FinanceRules.Reverse(plan, now, Drawer(1, 0)));
        var back = FinanceRules.Reverse(plan, now, Drawer(1, 0), now);
        back.FeeExpense.ShouldBe(-5m);
        back.Entries.Last(e => e.AccountId == 3).BalanceAfter.ShouldBe(0m);
    }

    [Fact]
    public void Supplier_reversal_posts_into_the_current_drawer()
    {
        var original = FinanceRules.Movement(1, Drawer(1, 80), -50);
        var result = FinanceRules.Reverse(original, Drawer(2, 10));
        original.Entries.Single().BalanceAfter.ShouldBe(30m);
        result.Entries.Single().BalanceAfter.ShouldBe(60m);
        result.Entries.Single().ShiftId.ShouldBe(12L);
        Should.Throw<InvalidOperationException>(() => FinanceRules.Reverse(original, Drawer(2, 10), alreadyReversed: true));
    }

    [Fact]
    public void Invalid_endpoints_and_ambiguous_fees_are_rejected()
    {
        var a = Drawer(1, 100);
        var b = Wallet(0);
        Should.Throw<ArgumentException>(() => FinanceRules.Transfer(a, a, 1));
        Should.Throw<ArgumentException>(() => FinanceRules.Transfer(a, b, 1, 1));
        Should.Throw<ArgumentException>(() => FinanceRules.Transfer(a, b, 1, 0, a));
        Should.Throw<ArgumentException>(() => FinanceRules.Transfer(a, b, 1, 1, Drawer(1, 99)));
        Should.Throw<ArgumentException>(() => FinanceRules.Transfer(a, b with { Account = b.Account with { BranchId = 2 } }, 1));
        Should.Throw<ArgumentException>(() => FinanceRules.Transfer(a, b with { Account = b.Account with { Active = false } }, 1));
        Should.Throw<ArgumentException>(() => FinanceRules.Transfer(a, b with { Account = b.Account with { WalletKey = "" } }, 1));
    }

    [Fact]
    public void Drawer_requires_its_own_open_shift()
    {
        var a = Drawer(1, 100);
        Should.Throw<ArgumentException>(() => FinanceRules.Movement(1, a with { Shift = null }, 1));
        Should.Throw<ArgumentException>(() => FinanceRules.Movement(1, a with { Shift = new(1, 1, 1, false) }, 1));
        Should.Throw<ArgumentException>(() => FinanceRules.Movement(1, a with { Shift = new(1, 1, 2, true) }, 1));
        Should.Throw<ArgumentException>(() => FinanceRules.Movement(1, a with { Shift = new(1, 2, 1, true) }, 1));
    }

    [Fact]
    public void Wallet_must_match_the_method_and_other_is_not_silently_mapped()
    {
        var a = Wallet(0).Account;
        FinanceRules.ValidateMethod(a, PaymentMethodKind.Wallet, 8);
        Should.Throw<ArgumentException>(() => FinanceRules.ValidateMethod(a, PaymentMethodKind.Wallet, 9));
        Should.Throw<ArgumentException>(() => FinanceRules.ValidateMethod(a, PaymentMethodKind.Cash, 1));
        Should.Throw<ArgumentException>(() => FinanceRules.ValidateMethod(a, PaymentMethodKind.Other, 8));
    }

    [Fact]
    public void One_piaster_is_valid_but_zero_and_subpiaster_entries_are_not()
    {
        FinanceRules.CustomerAmount(CustomerPaymentDirection.Refund, 0.01m).ShouldBe(-0.01m);
        FinanceRules.SupplierAmount(SupplierPaymentDirection.FromSupplier, 0.01m).ShouldBe(0.01m);
        FinanceRules.Movement(1, Wallet(0), 0.01m).Entries.Single().BalanceAfter.ShouldBe(0.01m);
        Should.Throw<ArgumentOutOfRangeException>(() => FinanceRules.Movement(1, Wallet(0), 0));
        Should.Throw<ArgumentOutOfRangeException>(() => FinanceRules.Movement(1, Wallet(0), 0.001m));
        Should.Throw<ArgumentOutOfRangeException>(() => FinanceRules.Transfer(Drawer(1, 5), Wallet(0), -1));
    }
}
