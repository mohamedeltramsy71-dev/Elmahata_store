using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class Group5ReconciliationTests(ApiFactory factory) : AccessTest(factory)
{
    [Fact]
    public async Task Sql_reconciliation_flags_a_balance_without_a_matching_ledger_entry()
    {
        await SeedAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branchId = await db.Branches.IgnoreQueryFilters().Where(b => b.IsMain).Select(b => b.Id).SingleAsync(Token);
        var walletMethod = await db.PaymentMethods.Where(m => m.Kind == PaymentMethodKind.Wallet).Select(m => m.Id).FirstAsync(Token);
        var wallet = new MoneyAccount
        {
            BranchId = branchId, Kind = AccountKind.Wallet, PaymentMethodId = walletMethod,
            Name = "Reconciliation probe", WalletKey = "reconciliation-probe", Balance = 10m,
        };
        db.MoneyAccounts.Add(wallet);
        await db.SaveChangesAsync(Token);

        var issue = (await ReadIssuesAsync(db, Token)).ShouldHaveSingleItem();
        issue.ShouldBe(("ACCOUNT_BALANCE", branchId, wallet.Id));
    }

    internal static async Task<List<(string Code, int BranchId, long Id)>> ReadIssuesAsync(AppDbContext db, CancellationToken token)
    {
        using var stream = typeof(Group5ReconciliationTests).Assembly.GetManifestResourceStream("FinanceReconcile.sql")!;
        using var source = new StreamReader(stream);
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = await source.ReadToEndAsync(token);
        await using var reader = await command.ExecuteReaderAsync(token);
        var results = new List<(string, int, long)>();
        while (await reader.ReadAsync(token))
        {
            results.Add((reader.GetString(0), reader.GetInt32(1), reader.GetInt64(2)));
        }

        return results;
    }
}
