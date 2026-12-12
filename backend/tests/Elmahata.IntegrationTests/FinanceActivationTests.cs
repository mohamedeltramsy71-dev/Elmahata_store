using Elmahata.Application.Finance;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class FinanceActivationTests(ApiFactory factory) : AccessTest(factory)
{
    [Fact]
    public async Task Activation_uses_counted_balances_once_and_leaves_other_branches_inactive()
    {
        var setup = await ArrangeAsync();
        await using var scope = CreateScope();
        var db = Context(scope);
        var old = Shift.Open(setup.Branch, setup.Terminal, setup.Owner, Factory.Clock.UtcNow.AddDays(-1), 500);
        db.Shifts.Add(old);
        await db.SaveChangesAsync(Token);
        old.Close(setup.Owner, Factory.Clock.UtcNow.AddHours(-1), 500, 500);
        await db.SaveChangesAsync(Token);
        var activation = await Service(scope).ActivateAsync(setup.Opening, Token);
        var accounts = await db.MoneyAccounts.OrderBy(a => a.Kind).ToListAsync(Token);
        accounts.Select(a => a.Balance).ToArray().ShouldBe(new[] { 100m, 0m });
        var entry = await db.MoneyEntries.SingleAsync(Token);
        entry.ShiftId.ShouldBeNull();
        entry.SignedAmount.ShouldBe(100m);
        entry.CreatedAtUtc.ShouldBe(activation.StartedAtUtc);
        (await db.MoneyTransactions.SingleAsync(Token)).Kind.ShouldBe(MoneyTransactionKind.Opening);
        (await db.Expenses.CountAsync(Token)).ShouldBe(0);
        (await db.FinanceActivations.CountAsync(Token)).ShouldBe(1);
        await Should.ThrowAsync<InvalidOperationException>(() => Service(scope).ActivateAsync(setup.Opening, Token));
        (await db.MoneyEntries.CountAsync(Token)).ShouldBe(1);
        (await db.Shifts.SingleAsync(Token)).ActualCash.ShouldBe(500m);
    }

    [Fact]
    public async Task Open_shift_and_missing_drawer_count_block_cutover()
    {
        var setup = await ArrangeAsync();
        await using var scope = CreateScope();
        var db = Context(scope);
        await Should.ThrowAsync<ArgumentException>(() => Service(scope).ActivateAsync(setup.Opening with { Drawers = [] }, Token));
        db.Shifts.Add(Shift.Open(setup.Branch, setup.Terminal, setup.Owner, Factory.Clock.UtcNow, 0));
        await db.SaveChangesAsync(Token);
        await Should.ThrowAsync<InvalidOperationException>(() => Service(scope).ActivateAsync(setup.Opening, Token));
        (await db.MoneyAccounts.AnyAsync(Token)).ShouldBeFalse();
        (await db.FinanceActivations.AnyAsync(Token)).ShouldBeFalse();
    }

    [Fact]
    public async Task Opening_failure_rolls_back_activation_accounts_and_number()
    {
        var setup = await ArrangeAsync();
        await using (var scope = CreateScope())
        {
            var db = Context(scope);
            db.SavingChanges += (_, _) =>
            {
                if (db.ChangeTracker.Entries<MoneyEntry>().Any(e => e.State == EntityState.Added))
                {
                    throw new InvalidOperationException("Injected opening failure");
                }
            };
            var failure = await Should.ThrowAsync<InvalidOperationException>(() =>
                Service(scope).ActivateAsync(setup.Opening, Token));
            failure.Message.ShouldBe("Injected opening failure");
        }

        await using var check = CreateScope();
        var persisted = Context(check);
        (await persisted.FinanceActivations.AnyAsync(Token)).ShouldBeFalse();
        (await persisted.MoneyAccounts.AnyAsync(Token)).ShouldBeFalse();
        (await persisted.MoneyTransactions.AnyAsync(Token)).ShouldBeFalse();
        (await persisted.DocumentSequences.SingleAsync(s => s.BranchId == setup.Branch
            && s.DocType == DocumentType.MoneyTransaction, Token)).LastNumber.ShouldBe(0L);
        await Service(check).ActivateAsync(setup.Opening, Token);
        (await persisted.MoneyEntries.CountAsync(Token)).ShouldBe(1);
    }

    [Fact]
    public async Task Simultaneous_activation_attempts_leave_one_opening()
    {
        var setup = await ArrangeAsync();
        async Task<bool> TryActivateAsync()
        {
            await using var scope = CreateScope();
            try
            {
                await Service(scope).ActivateAsync(setup.Opening, Token);
                return true;
            }
            catch (InvalidOperationException e) when (e.Message == "Finance is already active for this branch.")
            {
                return false;
            }
        }

        var results = await Task.WhenAll(TryActivateAsync(), TryActivateAsync());
        results.Count(success => success).ShouldBe(1);
        await using var scope = CreateScope();
        (await Context(scope).MoneyEntries.CountAsync(Token)).ShouldBe(1);
    }

    [Fact]
    public async Task Finance_migration_preserves_existing_branch_and_terminal_without_opening_funds()
    {
        await using var scope = CreateScope();
        var connection = new SqlConnectionStringBuilder(Context(scope).Database.GetConnectionString())
        {
            InitialCatalog = $"Elmahata_Finance_{Guid.NewGuid():N}_Test",
        };
        TestDatabaseGuard.EnsureTestDatabase(connection.ConnectionString);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using var db = new AppDbContext(options, new TestCurrentUser { HasAllBranchAccess = true });
        try
        {
            await db.GetService<IMigrator>().MigrateAsync("20261212021127_EnableDamagedSaleReturns", Token);
            var branch = new Branch { Name = "Legacy", CreatedAtUtc = Factory.Clock.UtcNow };
            db.Branches.Add(branch);
            await db.SaveChangesAsync(Token);
            var terminal = new Terminal
            {
                BranchId = branch.Id, MachineKey = "legacy-device", Name = "Existing drawer",
                CreatedAtUtc = Factory.Clock.UtcNow,
            };
            db.Terminals.Add(terminal);
            await db.SaveChangesAsync(Token);

            await db.Database.MigrateAsync(Token);
            db.ChangeTracker.Clear();
            (await db.Terminals.SingleAsync(Token)).Id.ShouldBe(terminal.Id);
            (await db.Branches.SingleAsync(Token)).Name.ShouldBe("Legacy");
            (await db.FinanceActivations.AnyAsync(Token)).ShouldBeFalse();
            (await db.MoneyAccounts.AnyAsync(Token)).ShouldBeFalse();
            (await db.MoneyEntries.AnyAsync(Token)).ShouldBeFalse();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private async Task<(int Branch, int Terminal, int Owner, FinanceOpening Opening)> ArrangeAsync()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        await using var scope = CreateScope();
        var db = Context(scope);
        var branch = await db.Branches.SingleAsync(Token);
        db.Branches.Add(new Branch { Name = "Unactivated" });
        var terminal = new Terminal { BranchId = branch.Id, Name = "Drawer", MachineKey = "finance-opening" };
        db.Terminals.Add(terminal);
        await db.SaveChangesAsync(Token);
        int method = (await db.PaymentMethods.FirstAsync(p => p.Kind == PaymentMethodKind.Wallet, Token)).Id;
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.HasAllBranchAccess = true;
        Factory.CurrentUser.UserId = owner.Id;
        return (branch.Id, terminal.Id, owner.Id, new(branch.Id, "Count witnessed",
            [new(terminal.Id, 100)], [new(method, "wallet-1", "Wallet", 0)]));
    }

    private static AppDbContext Context(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<AppDbContext>();
    private static FinanceActivationService Service(AsyncServiceScope scope) =>
        scope.ServiceProvider.GetRequiredService<FinanceActivationService>();
}
