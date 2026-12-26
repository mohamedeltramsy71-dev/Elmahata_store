using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.ServiceProviders;
using Elmahata.Domain.Shipping;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class FinanceProtectionTests : DatabaseTest
{
    public FinanceProtectionTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Theory]
    [InlineData(typeof(MoneyEntry), 9)]
    [InlineData(typeof(BenefitEvent), 7)]
    [InlineData(typeof(CarrierEntry), 5)]
    [InlineData(typeof(ServiceOperation), 3)]
    [InlineData(typeof(Elmahata.Domain.WebStore.WebReceipt), 10)]
    public async Task Runtime_grants_allow_inserts_and_protect_history_tables(Type historyType, int expectedCount)
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tables = db.Model.GetEntityTypes()
            .Where(t => t.ClrType.Namespace == historyType.Namespace
                && typeof(IAppendOnly).IsAssignableFrom(t.ClrType))
            .Select(t => t.GetTableName()!).ToArray();
        tables.Length.ShouldBe(expectedCount);
        using var reader = new StreamReader(typeof(FinanceProtectionTests).Assembly.GetManifestResourceStream("RuntimeLogin.sql")!);
        var lines = (await reader.ReadToEndAsync(token)).Split('\n', StringSplitOptions.TrimEntries);

        // Use only the expected permission statements, never the login or database creation batches.
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(token);
        await using var tx = (SqlTransaction)await connection.BeginTransactionAsync(token);
        await using var command = connection.CreateCommand();
        command.Transaction = tx;
        command.CommandText = "CREATE USER [FinanceProbe] WITHOUT LOGIN;";
        await command.ExecuteNonQueryAsync(token);
        string grant = lines.Single(s => s == "GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo] TO [$(AppLogin)];");
        command.CommandText = grant.Replace("$(AppLogin)", "FinanceProbe", StringComparison.Ordinal);
        await command.ExecuteNonQueryAsync(token);
        const string denyPrefix = "DENY UPDATE, DELETE ON OBJECT::[dbo].";
        const string denySuffix = " TO [$(AppLogin)];";
        var denials = lines.Where(line => line.StartsWith(denyPrefix, StringComparison.Ordinal)
            && line.EndsWith(denySuffix, StringComparison.Ordinal)).ToArray();
        foreach (string table in tables)
        {
            denials.Count(line => line == $"{denyPrefix}[{table}]{denySuffix}").ShouldBe(1, table);
        }

        foreach (string denial in denials)
        {
            command.CommandText = denial.Replace("$(AppLogin)", "FinanceProbe", StringComparison.Ordinal);
            await command.ExecuteNonQueryAsync(token);
        }

        if (historyType == typeof(ServiceOperation))
        {
            foreach (var table in new[] { "ServiceProviders", "ServiceMachines" })
            {
                var denial = lines.Single(line => line == $"DENY DELETE ON OBJECT::[dbo].[{table}]{denySuffix}");
                command.CommandText = denial.Replace("$(AppLogin)", "FinanceProbe", StringComparison.Ordinal);
                await command.ExecuteNonQueryAsync(token);
            }
        }

        command.CommandText = """
            EXECUTE AS USER = N'FinanceProbe';
            SELECT HAS_PERMS_BY_NAME(@name, 'OBJECT', 'INSERT')
                 + HAS_PERMS_BY_NAME(@name, 'OBJECT', 'UPDATE') * 2
                 + HAS_PERMS_BY_NAME(@name, 'OBJECT', 'DELETE') * 4;
            REVERT;
            """;
        var name = command.Parameters.Add("@name", System.Data.SqlDbType.NVarChar, 260);
        string[] mutableTables = ["MoneyAccounts", "ShippingOrders", "CarrierBranchBalances", "WebOrders", "WebRefusalBalances"];
        foreach (string table in tables.Concat(mutableTables))
        {
            name.Value = "dbo." + table;
            var actual = await command.ExecuteScalarAsync(token);
            actual.ShouldBe(mutableTables.Contains(table) ? 7 : 1, table);
        }

        if (historyType == typeof(ServiceOperation))
        {
            foreach (var table in new[] { "ServiceProviders", "ServiceMachines" })
            {
                name.Value = "dbo." + table;
                (await command.ExecuteScalarAsync(token)).ShouldBe(3, table);
            }

            command.CommandText = "EXECUTE AS USER = N'FinanceProbe';";
            await command.ExecuteNonQueryAsync(token);
            try
            {
                command.CommandText = "UPDATE [dbo].[ServiceOperations] SET [BusinessDate] = '20261220' WHERE [Id] = -1;";
                var update = await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync(token));
                update.Number.ShouldBe(229);
                command.CommandText = "DELETE FROM [dbo].[ServiceMachines] WHERE [Id] = -1;";
                var delete = await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync(token));
                delete.Number.ShouldBe(229);
            }
            finally
            {
                command.CommandText = "REVERT;";
                await command.ExecuteNonQueryAsync(CancellationToken.None);
            }
        }

        await tx.RollbackAsync(token);
    }

    [Fact]
    public async Task A_branch_user_cannot_read_or_write_another_branches_categories()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var a = new Branch { Name = "One" };
        var b = new Branch { Name = "Two" };
        db.Branches.AddRange(a, b);
        await db.SaveChangesAsync(token);
        db.ExpenseCategories.Add(new ExpenseCategory { BranchId = b.Id, Name = "Travel", NormalizedName = "TRAVEL" });
        await db.SaveChangesAsync(token);
        db.ChangeTracker.Clear();

        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.BranchId = a.Id;
        (await db.ExpenseCategories.AnyAsync(token)).ShouldBeFalse();
        var other = await db.ExpenseCategories.IgnoreQueryFilters().SingleAsync(token);
        other.Name = "Changed";
        await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
        db.ChangeTracker.Clear();
        Factory.CurrentUser.BranchId = b.Id;
        (await db.ExpenseCategories.SingleAsync(token)).Name.ShouldBe("Travel");
    }
}
