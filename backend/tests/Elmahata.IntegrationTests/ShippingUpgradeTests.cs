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
    public async Task Upgrading_group_six_preserves_legacy_delivery_without_creating_carrier_debt()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var fixture = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = new SqlConnectionStringBuilder(fixture.Database.GetConnectionString())
        {
            InitialCatalog = $"Elmahata_Shipping_{Guid.NewGuid():N}_Test",
        };
        TestDatabaseGuard.EnsureTestDatabase(connection.ConnectionString);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options;
        await using var db = new AppDbContext(options, new TestCurrentUser { HasAllBranchAccess = true });

        try
        {
            await db.GetService<IMigrator>().MigrateAsync("AddWebPromotionReturnHistory", token);
            var (invoiceId, webOrderKey) = await SeedLegacyDeliveryAsync(db, Factory.Clock.UtcNow, token);

            await db.Database.MigrateAsync(token);
            db.ChangeTracker.Clear();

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
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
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
