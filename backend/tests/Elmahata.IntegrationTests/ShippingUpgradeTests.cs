using System.Data;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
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
public sealed class ShippingUpgradeTests(ApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task Group_seven_upgrade_and_backup_restore_preserve_legacy_delivery()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var fixture = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = new SqlConnectionStringBuilder(fixture.Database.GetConnectionString())
        {
            InitialCatalog = $"Elmahata_Shipping_{Guid.NewGuid():N}_Test",
            Pooling = false,
        };
        TestDatabaseGuard.EnsureTestDatabase(connection.ConnectionString);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using var db = new AppDbContext(options, new TestCurrentUser { HasAllBranchAccess = true });

        var admin = new SqlConnectionStringBuilder(connection.ConnectionString) { InitialCatalog = "master" };
        await using var master = new SqlConnection(admin.ConnectionString);
        await master.OpenAsync(token);

        try
        {
            const string baseline = "AddWebPromotionReturnHistory";
            await db.GetService<IMigrator>().MigrateAsync(baseline, token);
            var (invoiceId, webOrderKey) = await SeedLegacyDeliveryAsync(db, Factory.Clock.UtcNow, token);
            await AssertLegacyReviewAsync(db, invoiceId, token);
            var originalMigrations = (await db.Database.GetAppliedMigrationsAsync(token)).ToArray();

            // Keep the uniquely named pre-upgrade backup in SQL Server's backup directory for inspection.
            await using var folderCommand = master.CreateCommand();
            folderCommand.CommandText = """
                SELECT COALESCE(NULLIF(CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultBackupPath')), N''),
                                CONVERT(nvarchar(4000), SERVERPROPERTY('InstanceDefaultDataPath')));
                """;
            var backupFolder = await folderCommand.ExecuteScalarAsync(token) as string
                ?? throw new InvalidOperationException("SQL Server did not report a backup directory.");
            var separator = backupFolder.Contains('/') ? '/' : '\\';
            string backup = $"{backupFolder.TrimEnd('/', '\\')}{separator}{connection.InitialCatalog}-Group7-H2.bak";
            string database = $"[{connection.InitialCatalog}]";

            await RunBackupCommandAsync($"BACKUP DATABASE {database} TO DISK = @backup WITH COPY_ONLY, CHECKSUM", backup);
            await RunBackupCommandAsync("RESTORE VERIFYONLY FROM DISK = @backup WITH CHECKSUM", backup);

            await db.Database.MigrateAsync(token);
            await AssertUpgradedAsync(db, invoiceId, webOrderKey, token);

            // No pooled connections are retained to this test database when it is restored.
            await RunBackupCommandAsync($"RESTORE DATABASE {database} FROM DISK = @backup WITH REPLACE, CHECKSUM", backup);
            db.ChangeTracker.Clear();
            (await db.Database.GetAppliedMigrationsAsync(token)).ToArray().ShouldBe(originalMigrations);
            await AssertLegacyReviewAsync(db, invoiceId, token);

            await db.Database.MigrateAsync(token);
            await AssertUpgradedAsync(db, invoiceId, webOrderKey, token);
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }

        async Task RunBackupCommandAsync(string sql, string backup)
        {
            await using var command = master.CreateCommand();
            command.CommandText = sql;
            command.CommandTimeout = 120;
            command.Parameters.Add("@backup", SqlDbType.NVarChar, 4000).Value = backup;
            await command.ExecuteNonQueryAsync(token);
        }
    }

    private static async Task AssertLegacyReviewAsync(AppDbContext db, long invoiceId, CancellationToken token)
    {
        await using var connection = new SqlConnection(db.Database.GetConnectionString());
        await connection.OpenAsync(token);
        await using var command = connection.CreateCommand();
        command.CommandText = await ShippingReconciliationTests.ReadScriptAsync("LegacyShippingReview.sql", token);
        await using var rows = await command.ExecuteReaderAsync(token);
        (await rows.NextResultAsync(token)).ShouldBeTrue();
        (await rows.ReadAsync(token)).ShouldBeTrue();
        rows.GetString(rows.GetOrdinal("ReviewClass")).ShouldBe("LEGACY_DELIVERY");
        rows.GetInt64(rows.GetOrdinal("InvoiceId")).ShouldBe(invoiceId);
        rows.IsDBNull(rows.GetOrdinal("ShippingOrderId")).ShouldBeTrue();
        rows.GetDecimal(rows.GetOrdinal("DueAtPosting")).ShouldBe(120m);
        (await rows.ReadAsync(token)).ShouldBeFalse();
    }

    private static async Task AssertUpgradedAsync(AppDbContext db, long invoiceId, Guid webOrderKey, CancellationToken token)
    {
        db.ChangeTracker.Clear();
        (await db.Database.GetPendingMigrationsAsync(token)).ShouldBeEmpty();
        await AssertLegacyReviewAsync(db, invoiceId, token);

        var invoice = await db.SaleInvoices.SingleAsync(row => row.Id == invoiceId, token);
        invoice.IsDelivery.ShouldBeTrue();
        invoice.DueAtPosting.ShouldBe(120m);
        invoice.DeliveryFee.ShouldBe(20m);
        invoice.ShippingRateId.ShouldBeNull();
        (await db.CustomerBranchBalances.SingleAsync(token)).Balance.ShouldBe(120m);
        var entry = await db.CustomerEntries.SingleAsync(token);
        entry.Kind.ShouldBe(CustomerEntryKind.Sale);
        entry.SaleInvoiceId.ShouldBe(invoiceId);
        entry.SignedAmount.ShouldBe(120m);
        entry.ShippingEffectId.ShouldBeNull();
        (await db.PriceDocuments.SingleAsync(token)).WebOrderKey.ShouldBe(webOrderKey);
        (await db.ShippingOrders.AnyAsync(token)).ShouldBeFalse();
        (await db.ShippingCustomerEffects.AnyAsync(token)).ShouldBeFalse();
        (await db.CarrierBranchBalances.AnyAsync(token)).ShouldBeFalse();
        (await db.CarrierEntries.AnyAsync(token)).ShouldBeFalse();
        (await ShippingReconciliationTests.ReadIssuesAsync(db, token)).ShouldBeEmpty();
    }

    private static async Task<(long InvoiceId, Guid WebOrderKey)> SeedLegacyDeliveryAsync(
        AppDbContext db, DateTime now, CancellationToken token)
    {
        var branch = new Branch { Name = "Legacy delivery branch", CreatedAtUtc = now };
        var user = new User { UserName = "shipping-legacy", FullName = "Legacy owner", UserType = UserType.Owner, CreatedAtUtc = now };
        var customer = new Customer
        {
            FullName = "Legacy customer", SearchName = "LEGACY CUSTOMER", Phone = "01012345678",
            NormalizedPhone = "+201012345678", CreatedAtUtc = now,
        };
        db.AddRange(branch, user, customer);
        await db.SaveChangesAsync(token);

        var terminal = new Terminal { BranchId = branch.Id, MachineKey = "legacy-delivery", Name = "Delivery terminal", CreatedAtUtc = now };
        db.Terminals.Add(terminal);
        await db.SaveChangesAsync(token);
        var shift = Shift.Open(branch.Id, terminal.Id, user.Id, now, 0m);
        shift.CreatedAtUtc = now;
        db.Shifts.Add(shift);
        await db.SaveChangesAsync(token);

        var invoice = new SaleInvoice
        {
            Number = "SI-2026-001", BranchId = branch.Id, ShiftId = shift.Id, PostedById = user.Id,
            CustomerId = customer.Id, PostedAtUtc = now, CreatedAtUtc = now, IsDelivery = true,
            GrossGoods = 100m, GoodsNet = 100m, DeliveryFee = 20m, Total = 120m, DueAtPosting = 120m,
        };
        var balance = new CustomerBranchBalance { CustomerId = customer.Id, BranchId = branch.Id, Balance = 120m, UpdatedAtUtc = now };
        var webOrderKey = Guid.NewGuid();
        var webPrice = new PriceDocument
        {
            Channel = PromotionChannel.Web, BranchId = branch.Id, WebOrderKey = webOrderKey,
            PricedAtUtc = now, QuoteFingerprint = new string('A', 64), GoodsGross = 100m, GoodsNet = 100m, Total = 100m,
        };
        long invoiceId = await LegacySaleInvoices.SeedAsync(db, invoice, token);
        db.AddRange(balance, webPrice);
        await db.SaveChangesAsync(token);

        // The old ledger table has no ShippingEffectId column.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO dbo.CustomerEntries
                (BranchId, CustomerId, Kind, SignedAmount, BalanceAfter, SaleInvoiceId, OccurredAtUtc, CreatedById)
            VALUES ({branch.Id}, {customer.Id}, 1, 120, 120, {invoiceId}, {now}, {user.Id});
            """, token);
        return (invoiceId, webOrderKey);
    }
}
