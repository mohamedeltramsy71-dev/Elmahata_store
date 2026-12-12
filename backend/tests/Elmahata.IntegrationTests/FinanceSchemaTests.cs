using Elmahata.Domain.Branches;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class FinanceSchemaTests : DatabaseTest
{
    public FinanceSchemaTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Drawer_is_branch_scoped_and_creation_does_not_activate_finance()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (a, b, terminal) = await ArrangeAsync(db, token);
        db.MoneyAccounts.Add(Drawer(a, terminal));
        await db.SaveChangesAsync(token);
        db.ChangeTracker.Clear();
        (await db.FinanceActivations.IgnoreQueryFilters().AnyAsync(token)).ShouldBeFalse();
        (await db.MoneyEntries.IgnoreQueryFilters().AnyAsync(token)).ShouldBeFalse();
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.BranchId = b;
        (await db.MoneyAccounts.AnyAsync(token)).ShouldBeFalse();
        Factory.CurrentUser.BranchId = a;
        (await db.MoneyAccounts.CountAsync(token)).ShouldBe(1);
    }

    [Theory]
    [InlineData("foreign")]
    [InlineData("negative")]
    [InlineData("duplicate")]
    [InlineData("missing")]
    public async Task Invalid_drawers_are_rejected_by_sql_server(string scenario)
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var (a, b, terminal) = await ArrangeAsync(db, token);
        if (scenario == "duplicate")
        {
            db.MoneyAccounts.Add(Drawer(a, terminal));
            await db.SaveChangesAsync(token);
        }

        db.ChangeTracker.Clear();
        var account = Drawer(scenario == "foreign" ? b : a, terminal);
        if (scenario == "negative")
        {
            account.Balance = -0.01m;
        }

        if (scenario == "missing")
        {
            account.TerminalId = null;
        }

        db.MoneyAccounts.Add(account);
        var error = await Should.ThrowAsync<DbUpdateException>(() => db.SaveChangesAsync(token));
        var sql = error.InnerException.ShouldBeOfType<SqlException>();
        sql.Number.ShouldBeOneOf(547, 2601, 2627);
        sql.Message.ShouldContain(scenario switch
        {
            "foreign" => "FK_MoneyAccounts_Terminals",
            "negative" => "CK_MoneyAccounts_Balance",
            "duplicate" => "IX_MoneyAccounts_TerminalId",
            _ => "CK_MoneyAccounts_Shape",
        });
    }

    private static MoneyAccount Drawer(int branchId, int terminalId) =>
        new() { BranchId = branchId, TerminalId = terminalId, Name = "Drawer", Kind = AccountKind.Drawer };

    private static async Task<(int A, int B, int Terminal)> ArrangeAsync(AppDbContext db, CancellationToken token)
    {
        var first = new Branch { Name = "A" };
        var second = new Branch { Name = "B" };
        db.Branches.AddRange(first, second);
        await db.SaveChangesAsync(token);
        var terminal = new Terminal { BranchId = first.Id, Name = "Cashier", MachineKey = "finance-test" };
        db.Terminals.Add(terminal);
        await db.SaveChangesAsync(token);
        return (first.Id, second.Id, terminal.Id);
    }
}
