using Elmahata.Application.Abstractions;
using Elmahata.Application.Finance;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class FinancePostingTests(ApiFactory factory) : AccessTest(factory)
{
    [Fact]
    public async Task Locks_and_posting_require_an_existing_transaction()
    {
        await using var scope = CreateScope();
        var locks = scope.ServiceProvider.GetRequiredService<IFinanceRowLocks>();
        await Should.ThrowAsync<InvalidOperationException>(() => locks.EmployeeAsync(1, Token));
        await Should.ThrowAsync<InvalidOperationException>(() => locks.AccountsAsync(1, [1], Token));
        await Should.ThrowAsync<InvalidOperationException>(() => Service(scope).MoveAsync(1, new(1), 1, "No transaction", Token));
    }

    [Fact]
    public async Task Default_cashier_cannot_post_manual_movements_or_transfers()
    {
        var data = await ArrangeAsync();
        var staff = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        Factory.CurrentUser.HasAllBranchAccess = false;
        Factory.CurrentUser.BranchId = data.Branch;
        Factory.CurrentUser.UserId = staff.Id;
        await Should.ThrowAsync<UnauthorizedAccessException>(() => MoveAsync(data, data.A, 10));
        await Should.ThrowAsync<UnauthorizedAccessException>(() => TransferAsync(
            new(data.Branch, new(data.A), new(data.B), 1, "Refused")));
        await using var scope = CreateScope();
        (await Context(scope).MoneyTransactions.AnyAsync(Token)).ShouldBeFalse();
    }

    [Fact]
    public async Task Posting_requires_activation_before_numbering()
    {
        var data = await ArrangeAsync(activate: false);
        await Should.ThrowAsync<InvalidOperationException>(() => MoveAsync(data, data.A, 10));
        await using var scope = CreateScope();
        var db = Context(scope);
        (await db.DocumentSequences.SingleAsync(s => s.DocType == DocumentType.MoneyTransaction, Token))
            .LastNumber.ShouldBe(0L);
        (await db.MoneyEntries.AnyAsync(Token)).ShouldBeFalse();
    }

    [Fact]
    public async Task Transfer_records_one_expense_and_preserves_entry_order_on_the_same_account()
    {
        var data = await ArrangeAsync();
        await MoveAsync(data, data.A, 300);
        var result = await TransferAsync(new(data.Branch, new(data.A), new(data.B), 300, "Transfer", 5, data.B));

        await using var scope = CreateScope();
        var db = Context(scope);
        var entries = await db.MoneyEntries.Where(x => x.TransactionId == result.Id).OrderBy(x => x.LineNo).ToListAsync(Token);
        entries.Select(e => e.SignedAmount).ToArray().ShouldBe(new[] { -300m, 300m, -5m });
        entries[2].Id.ShouldBeGreaterThan(entries[1].Id);
        entries[2].BalanceAfter.ShouldBe(295m);
        (await db.Expenses.SingleAsync(Token)).SignedAmount.ShouldBe(5m);
        (await db.MoneyAccounts.SumAsync(a => a.Balance, Token)).ShouldBe(295m);
        (await db.ActivityLogs.CountAsync(x => x.Action == "Finance.Posted", Token)).ShouldBe(2);
    }

    [Fact]
    public async Task Failed_fee_save_restores_number_header_entries_and_both_balances()
    {
        var data = await ArrangeAsync();
        await MoveAsync(data, data.A, 100);
        await using (var scope = CreateScope())
        {
            var db = Context(scope);
            await using var transaction = await db.Database.BeginTransactionAsync(Token);
            db.SavingChanges += (_, _) =>
            {
                if (db.ChangeTracker.Entries<Expense>().Any(e => e.State == EntityState.Added))
                {
                    throw new InvalidOperationException("Injected final save failure");
                }
            };
            var request = new TransferOrder(data.Branch, new(data.A), new(data.B), 90, "Rollback", 5, data.A);
            var error = await Should.ThrowAsync<InvalidOperationException>(() => Service(scope).TransferAsync(request, Token));
            error.Message.ShouldBe("Injected final save failure");
            if (transaction.SupportsSavepoints)
            {
                db.ChangeTracker.Clear();
                await AssertOriginalAsync(db, data);
            }
        }

        await using var check = CreateScope();
        await AssertOriginalAsync(Context(check), data);
    }

    [Fact]
    public async Task Competing_withdrawals_cannot_both_spend_the_same_balance()
    {
        var data = await ArrangeAsync();
        await MoveAsync(data, data.A, 100);
        async Task<bool> SpendAsync()
        {
            try
            {
                await MoveAsync(data, data.A, -80);
                return true;
            }
            catch (InvalidOperationException e) when (e.Message == "Insufficient funds.")
            {
                return false;
            }
        }

        var outcomes = await Task.WhenAll(SpendAsync(), SpendAsync());
        outcomes.Count(x => x).ShouldBe(1);
        await using var scope = CreateScope();
        (await Context(scope).MoneyAccounts.SingleAsync(x => x.Id == data.A, Token)).Balance.ShouldBe(20m);
    }

    [Fact]
    public async Task Opposite_transfers_lock_in_the_same_order()
    {
        var data = await ArrangeAsync();
        await MoveAsync(data, data.A, 100);
        await MoveAsync(data, data.B, 100);
        await Task.WhenAll(
            TransferAsync(new(data.Branch, new(data.A), new(data.B), 60, "Forward")),
            TransferAsync(new(data.Branch, new(data.B), new(data.A), 30, "Backward")));
        await using var scope = CreateScope();
        var db = Context(scope);
        (await db.MoneyAccounts.SingleAsync(a => a.Id == data.A, Token)).Balance.ShouldBe(70m);
        (await db.MoneyAccounts.SingleAsync(a => a.Id == data.B, Token)).Balance.ShouldBe(130m);
        (await db.MoneyEntries.CountAsync(Token)).ShouldBe(6);
    }

    [Fact]
    public async Task Account_is_reloaded_after_lock_and_backdating_is_rejected()
    {
        var data = await ArrangeAsync();
        await using var scope = CreateScope();
        var db = Context(scope);
        var stale = await db.MoneyAccounts.SingleAsync(a => a.Id == data.A, Token);
        await MoveAsync(data, data.A, 50);
        await using var tx = await db.Database.BeginTransactionAsync(Token);
        await Service(scope).MoveAsync(data.Branch, new(data.A), -10, "Fresh", Token);
        stale.Balance.ShouldBe(40m);
        Factory.Clock.Advance(TimeSpan.FromDays(-1));
        await Should.ThrowAsync<InvalidOperationException>(() => Service(scope).MoveAsync(data.Branch, new(data.A), 1, "Old", Token));
        await tx.RollbackAsync(Token);
    }

    [Fact]
    public async Task Transfer_rejects_a_future_destination_entry_before_numbering()
    {
        var data = await ArrangeAsync();
        await MoveAsync(data, data.A, 50m);
        Factory.Clock.Advance(TimeSpan.FromMinutes(2));
        await MoveAsync(data, data.B, 20m);
        Factory.Clock.Advance(TimeSpan.FromMinutes(-1));

        var error = await Should.ThrowAsync<InvalidOperationException>(() =>
            TransferAsync(new(data.Branch, new(data.A), new(data.B), 10m, "Backdated")));
        error.Message.ShouldBe("Account chronology or ledger balance mismatch.");

        await using var scope = CreateScope();
        var db = Context(scope);
        (await db.MoneyAccounts.SingleAsync(account => account.Id == data.A, Token)).Balance.ShouldBe(50m);
        (await db.MoneyAccounts.SingleAsync(account => account.Id == data.B, Token)).Balance.ShouldBe(20m);
        (await db.MoneyTransactions.CountAsync(Token)).ShouldBe(2);
        (await db.MoneyEntries.CountAsync(Token)).ShouldBe(2);
        (await db.DocumentSequences.SingleAsync(sequence => sequence.DocType == DocumentType.MoneyTransaction, Token))
            .LastNumber.ShouldBe(2L);
    }

    [Fact]
    public async Task Drawer_requires_a_matching_open_shift()
    {
        var data = await ArrangeAsync();
        await using var scope = CreateScope();
        var db = Context(scope);
        var device = new Terminal { BranchId = data.Branch, Name = "Till", MachineKey = "B3-Till" };
        db.Terminals.Add(device);
        await db.SaveChangesAsync(Token);
        var drawer = new MoneyAccount { BranchId = data.Branch, Kind = AccountKind.Drawer, Name = "Till", TerminalId = device.Id };
        var shift = Shift.Open(data.Branch, device.Id, data.Owner, Factory.Clock.UtcNow, 0);
        db.MoneyAccounts.Add(drawer);
        db.Shifts.Add(shift);
        await db.SaveChangesAsync(Token);
        await using var tx = await db.Database.BeginTransactionAsync(Token);
        await Should.ThrowAsync<ArgumentException>(() => Service(scope).MoveAsync(data.Branch, new(drawer.Id), 1, "Missing", Token));
        await Service(scope).MoveAsync(data.Branch, new(drawer.Id, shift.Id), 1, "Counted", Token);
        (await db.MoneyEntries.SingleAsync(Token)).ShiftId.ShouldBe(shift.Id);
        await tx.CommitAsync(Token);
    }

    [Fact]
    public async Task Employee_lock_respects_branch_scope()
    {
        var data = await ArrangeAsync();
        await using var scope = CreateScope();
        var db = Context(scope);
        var employee = new Employee { UserId = data.Owner };
        db.Employees.Add(employee);
        await db.SaveChangesAsync(Token);
        var locks = scope.ServiceProvider.GetRequiredService<IFinanceRowLocks>();
        await using var tx = await db.Database.BeginTransactionAsync(Token);
        (await locks.EmployeeAsync(employee.Id, Token)).Id.ShouldBe(employee.Id);
        Factory.CurrentUser.HasAllBranchAccess = false;
        Factory.CurrentUser.BranchId = data.Branch;
        await Should.ThrowAsync<InvalidOperationException>(() => locks.EmployeeAsync(employee.Id, Token));
    }

    private static async Task AssertOriginalAsync(AppDbContext db, Scenario data)
    {
        (await db.MoneyTransactions.CountAsync(Token)).ShouldBe(1);
        (await db.MoneyEntries.CountAsync(Token)).ShouldBe(1);
        (await db.Expenses.CountAsync(Token)).ShouldBe(0);
        (await db.MoneyAccounts.SingleAsync(a => a.Id == data.A, Token)).Balance.ShouldBe(100m);
        (await db.MoneyAccounts.SingleAsync(a => a.Id == data.B, Token)).Balance.ShouldBe(0m);
        (await db.DocumentSequences.SingleAsync(s => s.DocType == DocumentType.MoneyTransaction, Token)).LastNumber.ShouldBe(1L);
    }

    private async Task<Scenario> ArrangeAsync(bool activate = true)
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.HasAllBranchAccess = true;
        Factory.CurrentUser.UserId = owner.Id;
        await using var scope = CreateScope();
        var db = Context(scope);
        int branch = (await db.Branches.SingleAsync(Token)).Id;
        int method = (await db.PaymentMethods.FirstAsync(p => p.Kind == PaymentMethodKind.Wallet, Token)).Id;
        if (activate)
        {
            db.FinanceActivations.Add(new FinanceActivation
            {
                BranchId = branch, StartedAtUtc = Factory.Clock.UtcNow.AddDays(-2), ActivatedById = owner.Id, Reason = "Test",
            });
        }

        MoneyAccount Wallet(string key) => new()
        {
            BranchId = branch, Kind = AccountKind.Wallet, PaymentMethodId = method, Name = key, WalletKey = key,
        };
        var a = Wallet("A");
        var b = Wallet("B");
        db.MoneyAccounts.AddRange(a, b);
        await db.SaveChangesAsync(Token);
        return new(branch, owner.Id, a.Id, b.Id);
    }

    private async Task MoveAsync(Scenario data, long accountId, decimal amount)
    {
        await using var scope = CreateScope();
        await using var tx = await Context(scope).Database.BeginTransactionAsync(Token);
        await Service(scope).MoveAsync(data.Branch, new(accountId), amount, "Movement", Token);
        await tx.CommitAsync(Token);
    }

    private async Task<MoneyTransaction> TransferAsync(TransferOrder request)
    {
        await using var scope = CreateScope();
        await using var tx = await Context(scope).Database.BeginTransactionAsync(Token);
        var result = await Service(scope).TransferAsync(request, Token);
        await tx.CommitAsync(Token);
        return result;
    }

    private static AppDbContext Context(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<AppDbContext>();
    private static MoneyPostingService Service(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<MoneyPostingService>();
    private sealed record Scenario(int Branch, int Owner, long A, long B);
}
