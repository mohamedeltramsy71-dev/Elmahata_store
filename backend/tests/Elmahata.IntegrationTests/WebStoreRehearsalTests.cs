using System.Data;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Domain.ServiceProviders;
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
public sealed class WebStoreRehearsalTests(ApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task Group_eight_backup_restores_to_a_new_database_and_passes_upgrade_checks()
    {
        const string groupEight = "20261220015557_AddServiceProviderSchema";
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var fixture = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = Guid.NewGuid().ToString("N");
        var source = new SqlConnectionStringBuilder(fixture.Database.GetConnectionString())
        {
            InitialCatalog = $"Elmahata_G3_Source_{id}_Test",
            Pooling = false,
        };
        var restored = new SqlConnectionStringBuilder(source.ConnectionString)
        {
            InitialCatalog = $"Elmahata_G3_Restored_{id}_Test",
        };
        TestDatabaseGuard.EnsureTestDatabase(source.ConnectionString);
        TestDatabaseGuard.EnsureTestDatabase(restored.ConnectionString);
        await using var sourceDb = CreateContext(source);
        await using var restoredDb = CreateContext(restored);
        var admin = new SqlConnectionStringBuilder(source.ConnectionString) { InitialCatalog = "master" };
        await using var master = new SqlConnection(admin.ConnectionString);
        await master.OpenAsync(token);

        string sourceName = source.InitialCatalog;
        string restoredName = restored.InitialCatalog;
        await ExecuteAsync($"""
            IF DB_ID(N'{sourceName}') IS NOT NULL OR DB_ID(N'{restoredName}') IS NOT NULL
                THROW 51000, 'A rehearsal database already exists.', 1;
            """);
        bool restoreAttempted = false;
        try
        {
            await sourceDb.GetService<IMigrator>().MigrateAsync(groupEight, token);
            var branch = new Branch { Name = "Group 8 rehearsal branch" };
            var owner = new User { FullName = "Rehearsal owner", UserName = "web-rehearsal-owner", UserType = UserType.Owner };
            sourceDb.AddRange(branch, owner);
            await sourceDb.SaveChangesAsync(token);
            var provider = new ServiceCompany
            {
                BranchId = branch.Id, CreatedById = owner.Id, CreatedAtUtc = Factory.Clock.UtcNow,
                Name = "Legacy provider", NormalizedName = "LEGACY PROVIDER",
            };
            sourceDb.ServiceProviders.Add(provider);
            await sourceDb.SaveChangesAsync(token);
            var oldMigrations = (await sourceDb.Database.GetAppliedMigrationsAsync(token)).ToArray();
            oldMigrations.Last().ShouldBe(groupEight);

            await using var locate = master.CreateCommand();
            locate.CommandText = """
                SELECT COALESCE(NULLIF(CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultBackupPath')), N''),
                                CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultDataPath')));
                """;
            var folder = await locate.ExecuteScalarAsync(token) as string
                ?? throw new InvalidOperationException("SQL Server did not report a backup directory.");
            char separator = folder.Contains('/') ? '/' : '\\';
            string backup = $"{folder.TrimEnd('/', '\\')}{separator}{sourceName}.bak";
            TestContext.Current.TestOutputHelper?.WriteLine($"Synthetic backup file on SQL Server: {backup}");

            await ExecuteAsync($"BACKUP DATABASE [{sourceName}] TO DISK = @backup WITH COPY_ONLY, CHECKSUM", backup);
            await ExecuteAsync("RESTORE VERIFYONLY FROM DISK = @backup WITH CHECKSUM", backup);
            var moves = await RestoreMovesAsync(master, backup, restoredName, token);
            restoreAttempted = true;
            await ExecuteAsync($"RESTORE DATABASE [{restoredName}] FROM DISK = @backup WITH CHECKSUM, RECOVERY, {moves}", backup);
            await ExecuteAsync($"DBCC CHECKDB (N'{restoredName}') WITH NO_INFOMSGS, ALL_ERRORMSGS;");
            (await restoredDb.Database.GetAppliedMigrationsAsync(token)).ShouldBe(oldMigrations);
            await AssertProviderAsync();

            var expectedMigrations = restoredDb.Database.GetMigrations().ToArray();
            await restoredDb.Database.MigrateAsync(token);
            await restoredDb.Database.MigrateAsync(token);
            (await restoredDb.Database.GetAppliedMigrationsAsync(token)).ShouldBe(expectedMigrations);
            (await restoredDb.Database.GetPendingMigrationsAsync(token)).ShouldBeEmpty();
            (await sourceDb.Database.GetAppliedMigrationsAsync(token)).ShouldBe(oldMigrations);
            await AssertProviderAsync();
            await ExecuteAsync($"DBCC CHECKDB (N'{restoredName}') WITH NO_INFOMSGS, ALL_ERRORMSGS;");

            await RuntimeDatabasePermissionTests.AssertRuntimePermissionsAsync(restoredDb, token);
            TestContext.Current.TestOutputHelper?.WriteLine("Runtime permission checks passed on the restored database.");
            await AssertReconciledAsync(restoredDb, "FinanceReconcile.sql", 1, token);
            await AssertReconciledAsync(restoredDb, "PromotionReconcile.sql", 7, token);
            await AssertReconciledAsync(restoredDb, "ShippingReconcile.sql", 1, token);
            await AssertReconciledAsync(restoredDb, "ServiceReconcile.sql", 2, token);
            await AssertReconciledAsync(restoredDb, token);

            async Task AssertProviderAsync()
            {
                var row = await restoredDb.ServiceProviders.AsNoTracking().SingleAsync(token);
                row.Id.ShouldBe(provider.Id);
                row.BranchId.ShouldBe(branch.Id);
                row.CreatedById.ShouldBe(owner.Id);
                row.Name.ShouldBe(provider.Name);
            }
        }
        finally
        {
            try
            {
                if (restoreAttempted)
                    await restoredDb.Database.EnsureDeletedAsync(CancellationToken.None);
            }
            finally
            {
                await sourceDb.Database.EnsureDeletedAsync(CancellationToken.None);
            }
        }

        async Task ExecuteAsync(string sql, string? backup = null)
        {
            await using var command = master.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 120;
            if (backup is not null)
                command.Parameters.Add("@backup", SqlDbType.NVarChar, 4000).Value = backup;
            await command.ExecuteNonQueryAsync(token);
        }
    }

    private static AppDbContext CreateContext(SqlConnectionStringBuilder connection) =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options,
            new TestCurrentUser { HasAllBranchAccess = true });

    private static async Task<string> RestoreMovesAsync(SqlConnection master, string backup, string target, CancellationToken token)
    {
        await using var command = master.CreateCommand();
        command.CommandText = "RESTORE FILELISTONLY FROM DISK = @backup;";
        command.Parameters.Add("@backup", SqlDbType.NVarChar, 4000).Value = backup;
        await using var rows = await command.ExecuteReaderAsync(token);
        var moves = new List<string>();
        var fileTypes = new List<string>();
        while (await rows.ReadAsync(token))
        {
            string type = rows.GetString(rows.GetOrdinal("Type")).Trim();
            string logical = rows.GetString(rows.GetOrdinal("LogicalName"));
            string original = rows.GetString(rows.GetOrdinal("PhysicalName"));
            int separator = original.LastIndexOfAny(['/', '\\']);
            if (separator < 0 || type is not ("D" or "L"))
                throw new InvalidOperationException("Unexpected file layout in the synthetic backup.");
            string extension = type == "D" ? "mdf" : "ldf";
            string destination = $"{original[..(separator + 1)]}{target}.{extension}";
            moves.Add($"MOVE {SqlString(logical)} TO {SqlString(destination)}");
            fileTypes.Add(type);
        }
        fileTypes.Order().ShouldBe(new[] { "D", "L" });
        return string.Join(", ", moves);

        static string SqlString(string value) => "N'" + value.Replace("'", "''", StringComparison.Ordinal) + "'";
    }

    internal static Task AssertReconciledAsync(AppDbContext db, CancellationToken token) =>
        AssertReconciledAsync(db, "WebReconcile.sql", 1, token);

    private static async Task AssertReconciledAsync(AppDbContext db, string resource, int expectedSets, CancellationToken token)
    {
        var assembly = typeof(WebStoreRehearsalTests).Assembly;
        using var script = new StreamReader(assembly.GetManifestResourceStream(resource)
            ?? throw new InvalidOperationException($"Missing reconciliation script: {resource}"));
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = await script.ReadToEndAsync(token);
        await using var rows = await command.ExecuteReaderAsync(token);
        int sets = 0;
        int backlog = 0;
        var issues = new List<string>();
        do
        {
            ++sets;
            bool operational = resource == "ServiceReconcile.sql" && sets == 2;
            while (await rows.ReadAsync(token))
            {
                if (operational)
                    ++backlog;
                else
                    issues.Add(rows.GetString(0));
            }
        }
        while (await rows.NextResultAsync(token));

        sets.ShouldBe(expectedSets, resource);
        issues.ShouldBeEmpty(resource);
        TestContext.Current.TestOutputHelper?.WriteLine($"{resource}: 0 integrity issues across {sets} result set(s).");
        if (resource == "ServiceReconcile.sql")
            TestContext.Current.TestOutputHelper?.WriteLine($"Service operational backlog: {backlog} row(s).");
    }
}
