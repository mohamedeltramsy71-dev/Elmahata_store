using Elmahata.Domain.Common;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;
using System.Text.RegularExpressions;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class RuntimeDatabasePermissionTests(ApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task Complete_runtime_grant_batches_protect_all_history_and_migration_metadata()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await AssertRuntimePermissionsAsync(db, token);
    }

    internal static async Task AssertRuntimePermissionsAsync(AppDbContext db, CancellationToken token)
    {
        string connectionString = db.Database.GetConnectionString()!;
        TestDatabaseGuard.EnsureTestDatabase(connectionString);
        using var reader = new StreamReader(typeof(RuntimeDatabasePermissionTests).Assembly.GetManifestResourceStream("RuntimeLogin.sql")!);
        string script = await reader.ReadToEndAsync(token);
        const string start = "-- Data only: no creating, altering or dropping of tables.";
        int offset = script.IndexOf(start, StringComparison.Ordinal);
        offset.ShouldBeGreaterThanOrEqualTo(0);
        string grants = script[offset..].Replace("$(AppLogin)", "RuntimeG1Probe", StringComparison.Ordinal);
        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(token);
        await using var transaction = (SqlTransaction)await connection.BeginTransactionAsync(token);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "CREATE USER [RuntimeG1Probe] WITHOUT LOGIN;";
        await command.ExecuteNonQueryAsync(token);

        // Execute the real database permission and verification batches, not server login provisioning.
        foreach (string batch in Regex.Split(grants, @"(?im)^\s*GO\s*$").Where(s => !string.IsNullOrWhiteSpace(s)))
        {
            command.CommandText = batch;
            await command.ExecuteNonQueryAsync(token);
        }

        command.CommandText = "EXECUTE AS USER = N'RuntimeG1Probe';";
        await command.ExecuteNonQueryAsync(token);
        try
        {
            string[] tables = db.Model.GetEntityTypes()
                .Where(t => typeof(IAppendOnly).IsAssignableFrom(t.ClrType))
                .Select(t => t.GetTableName()!).Distinct().ToArray();
            tables.Length.ShouldBe(39);
            foreach (string table in tables)
            {
                command.CommandText = """
                    SELECT HAS_PERMS_BY_NAME(@name, 'OBJECT', 'SELECT')
                        + HAS_PERMS_BY_NAME(@name, 'OBJECT', 'INSERT') * 2
                        + HAS_PERMS_BY_NAME(@name, 'OBJECT', 'UPDATE') * 4
                        + HAS_PERMS_BY_NAME(@name, 'OBJECT', 'DELETE') * 8;
                    """;
                command.Parameters.Clear();
                command.Parameters.AddWithValue("@name", "dbo." + table);
                (await command.ExecuteScalarAsync(token)).ShouldBe(3, table);
            }
            command.Parameters.Clear();
            command.CommandText = """
                INSERT INTO dbo.ActivityLogs (CreatedAtUtc, Action, EntityType)
                VALUES ('20261220', N'G1Fixture', N'G1Fixture');
                SELECT COUNT(*) FROM dbo.ActivityLogs WHERE Action=N'G1Fixture';
                """;
            (await command.ExecuteScalarAsync(token)).ShouldBe(1);
            foreach (string denied in new[]
            {
                "UPDATE dbo.ActivityLogs SET Action=N'changed' WHERE Action=N'G1Fixture';",
                "DELETE FROM dbo.ActivityLogs WHERE Action=N'G1Fixture';",
                "UPDATE dbo.WebOrderEvents SET Kind=N'changed' WHERE Id=-1;",
                "DELETE FROM dbo.WebOrderEvents WHERE Id=-1;",
                "DELETE FROM dbo.__EFMigrationsHistory WHERE 1=0;",
                "UPDATE dbo.WebRequestKeys SET RequestDigest=N'changed' WHERE Id=-1;",
                "UPDATE dbo.WebGuestSessions SET SessionHash=N'changed' WHERE Id=-1;",
                "UPDATE dbo.WebPaymentProofs SET DeclaredAmount=1 WHERE Id=-1;"
            })
            {
                command.CommandText = denied;
                var failure = await Should.ThrowAsync<SqlException>(() => command.ExecuteNonQueryAsync(token));
                (failure.Number is 229 or 230).ShouldBeTrue(denied);
            }
            command.CommandText = "SELECT COUNT(*) FROM dbo.ActivityLogs WHERE Action=N'G1Fixture';";
            (await command.ExecuteScalarAsync(token)).ShouldBe(1);
        }
        finally
        {
            command.Parameters.Clear();
            command.CommandText = "REVERT;";
            await command.ExecuteNonQueryAsync(CancellationToken.None);
        }
        await transaction.RollbackAsync(token);
    }

    [Fact]
    public async Task Web_order_events_are_also_append_only_in_the_ef_boundary()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entry = new Elmahata.Domain.WebStore.WebOrderEvent { Id = -1, BranchId = 1 };
        db.Attach(entry);
        db.Entry(entry).Property(e => e.Kind).CurrentValue = "changed";
        var error = await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
        error.Message.ShouldContain("append only");
        db.ChangeTracker.Clear();
        db.Attach(entry);
        db.Remove(entry);
        error = await Should.ThrowAsync<InvalidOperationException>(() => db.SaveChangesAsync(token));
        error.Message.ShouldContain("append only");
    }
}
