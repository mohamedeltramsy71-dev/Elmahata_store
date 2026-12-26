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
    public async Task Group_eight_backup_can_be_restored_and_upgraded_again()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var fixture = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = new SqlConnectionStringBuilder(fixture.Database.GetConnectionString())
        {
            InitialCatalog = $"Elmahata_Web_{Guid.NewGuid():N}_Test", Pooling = false,
        };
        TestDatabaseGuard.EnsureTestDatabase(connection.ConnectionString);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using var db = new AppDbContext(options, new TestCurrentUser { HasAllBranchAccess = true });
        var admin = new SqlConnectionStringBuilder(connection.ConnectionString) { InitialCatalog = "master" };
        await using var master = new SqlConnection(admin.ConnectionString);
        await master.OpenAsync(token);
        string database = $"[{connection.InitialCatalog}]";

        try
        {
            await db.GetService<IMigrator>().MigrateAsync("20261220015557_AddServiceProviderSchema", token);
            var branch = new Branch { Name = "Group 8 rehearsal branch" };
            var owner = new User { FullName = "Rehearsal owner", UserName = "web-rehearsal-owner", UserType = UserType.Owner };
            db.AddRange(branch, owner);
            await db.SaveChangesAsync(token);
            var provider = new ServiceCompany
            {
                BranchId = branch.Id, CreatedById = owner.Id, CreatedAtUtc = Factory.Clock.UtcNow,
                Name = "Legacy provider", NormalizedName = "LEGACY PROVIDER",
            };
            db.ServiceProviders.Add(provider);
            await db.SaveChangesAsync(token);
            var versionEight = (await db.Database.GetAppliedMigrationsAsync(token)).ToArray();
            versionEight.Last().ShouldBe("20261220015557_AddServiceProviderSchema");

            await using var locate = master.CreateCommand();
            locate.CommandText = """
                SELECT COALESCE(NULLIF(CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultBackupPath')), N''),
                                CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultDataPath')));
                """;
            var folder = await locate.ExecuteScalarAsync(token) as string
                ?? throw new InvalidOperationException("SQL Server did not report a backup directory.");
            char separator = folder.Contains('/') ? '/' : '\\';
            string backup = $"{folder.TrimEnd('/', '\\')}{separator}{connection.InitialCatalog}-Group9-M2.bak";
            await ExecuteAsync($"BACKUP DATABASE {database} TO DISK = @backup WITH COPY_ONLY, CHECKSUM", backup);
            await ExecuteAsync("RESTORE VERIFYONLY FROM DISK = @backup WITH CHECKSUM", backup);
            await UpgradeAsync();

            await ExecuteAsync($"RESTORE DATABASE {database} FROM DISK = @backup WITH REPLACE, CHECKSUM", backup);
            db.ChangeTracker.Clear();
            (await db.Database.GetAppliedMigrationsAsync(token)).ShouldBe(versionEight);
            (await db.ServiceProviders.AsNoTracking().SingleAsync(row => row.Id == provider.Id, token)).Name.ShouldBe(provider.Name);
            await UpgradeAsync();

            async Task UpgradeAsync()
            {
                await db.Database.MigrateAsync(token);
                (await db.Database.GetPendingMigrationsAsync(token)).ShouldBeEmpty();
                (await db.ServiceProviders.AsNoTracking().SingleAsync(row => row.Id == provider.Id, token)).Name.ShouldBe(provider.Name);
                (await db.WebOrders.AnyAsync(token)).ShouldBeFalse();
                await AssertReconciledAsync(db, token);
            }
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }

        async Task ExecuteAsync(string sql, string backup)
        {
            await using var command = master.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 120;
            command.Parameters.Add("@backup", SqlDbType.NVarChar, 4000).Value = backup;
            await command.ExecuteNonQueryAsync(token);
        }
    }

    internal static async Task AssertReconciledAsync(AppDbContext db, CancellationToken token)
    {
        using var script = new StreamReader(typeof(WebStoreRehearsalTests).Assembly.GetManifestResourceStream("WebReconcile.sql")!);
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = await script.ReadToEndAsync(token);
        await using var rows = await command.ExecuteReaderAsync(token);
        var issues = new List<string>();
        while (await rows.ReadAsync(token))
        {
            issues.Add($"{rows.GetString(0)} for branch {rows.GetInt32(1)}, record {rows.GetInt64(2)}");
        }
        issues.ShouldBeEmpty();
    }
}
