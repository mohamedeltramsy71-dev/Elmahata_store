using Elmahata.Application.Printing;
using Elmahata.Application.Sales;
using Elmahata.Application.Settings;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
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
public sealed class PromotionsUpgradeTests(ApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task Upgrading_group_five_keeps_the_original_receipt_return_and_money_history()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var fixture = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = new SqlConnectionStringBuilder(fixture.Database.GetConnectionString())
        {
            InitialCatalog = $"Elmahata_Promotions_{Guid.NewGuid():N}_Test",
        };
        TestDatabaseGuard.EnsureTestDatabase(connection.ConnectionString);
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlServer(connection.ConnectionString).Options;
        var currentUser = new TestCurrentUser { HasAllBranchAccess = true };
        await using var db = new AppDbContext(options, currentUser);

        try
        {
            await db.GetService<IMigrator>().MigrateAsync("AddFinancePayrollSchema", token);
            long invoiceId = await SeedHistoryAsync(db, Factory.Clock.UtcNow, token);
            var reader = new SaleDocumentReader(db, new SettingsReader(db, currentUser),
                new TerminalPrinterReader(db), new PrintProfileReader(db));
            var before = await db.SaleInvoices.Where(invoice => invoice.Id == invoiceId)
                .Select(invoice => new { invoice.Number, invoice.Total, invoice.PaidAtPosting }).SingleAsync(token);
            var beforeNet = await db.SaleInvoiceLines.Where(line => line.InvoiceId == invoiceId)
                .Select(line => line.NetAmount).SingleAsync(token);

            await db.Database.MigrateAsync(token);
            db.ChangeTracker.Clear();
            var after = (await reader.ReceiptAsync(invoiceId, null, includePrint: false, token)).Value;
            after.Invoice.Number.ShouldBe(before.Number);
            after.Total.ShouldBe(before.Total);
            after.Paid.ShouldBe(before.PaidAtPosting);
            after.Lines.Single().NetAmount.ShouldBe(beforeNet);
            after.Total.ShouldBe(180m);
            (await db.SaleReturnLines.SingleAsync(token)).NetRefund.ShouldBe(90m);
            (await db.MoneyEntries.SingleAsync(token)).SignedAmount.ShouldBe(500m);
            (await db.MoneyAccounts.SingleAsync(token)).Balance.ShouldBe(500m);
            (await db.PriceDocuments.AnyAsync(token)).ShouldBeFalse();
        }
        finally
        {
            await db.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }

    private static async Task<long> SeedHistoryAsync(AppDbContext db, DateTime now, CancellationToken token)
    {
        var branch = new Branch { Name = "Legacy branch", CreatedAtUtc = now };
        var user = new User { UserName = "legacy-owner", FullName = "Legacy owner", UserType = UserType.Owner, CreatedAtUtc = now };
        var variant = new ProductVariant
        {
            Product = new Product { Name = "Legacy goods", SearchText = "LEGACY GOODS", CreatedAtUtc = now },
            DisplayName = "Legacy variant", SearchText = "LEGACY VARIANT", SalePrice = 100m, MinSalePrice = 80m, CreatedAtUtc = now,
        };
        db.AddRange(branch, user, variant);
        await db.SaveChangesAsync(token);
        var terminal = new Terminal { BranchId = branch.Id, MachineKey = "legacy-terminal", Name = "Legacy terminal", CreatedAtUtc = now };
        db.Terminals.Add(terminal);
        await db.SaveChangesAsync(token);

        var shift = Shift.Open(branch.Id, terminal.Id, user.Id, now, 500m);
        shift.CreatedAtUtc = now;
        var account = new MoneyAccount { BranchId = branch.Id, TerminalId = terminal.Id, Kind = AccountKind.Drawer, Name = "Legacy drawer", Balance = 500m };
        var opening = new MoneyTransaction { BranchId = branch.Id, ActorId = user.Id, OccurredAtUtc = now, Kind = MoneyTransactionKind.Opening };
        db.AddRange(shift, account, opening);
        await db.SaveChangesAsync(token);
        db.MoneyEntries.Add(new MoneyEntry
        {
            BranchId = branch.Id, TransactionId = opening.Id, AccountId = account.Id, ShiftId = shift.Id,
            LineNo = 1, Role = EntryRole.Receipt, SignedAmount = 500m, BalanceAfter = 500m, CreatedAtUtc = now,
        });

        var invoice = new SaleInvoice
        {
            Number = "SI-2026-0001", BranchId = branch.Id, ShiftId = shift.Id, PostedById = user.Id,
            PostedAtUtc = now, CreatedAtUtc = now, GrossGoods = 200m, LineDiscountTotal = 20m, GoodsNet = 180m, Total = 180m, PaidAtPosting = 180m,
        };
        long invoiceId = await LegacySaleInvoices.SeedAsync(db, invoice, token);
        var line = new SaleInvoiceLine
        {
            InvoiceId = invoiceId, LineNo = 1, Quantity = 2, VariantId = variant.Id, CatalogUnitPrice = 100m, ChargedUnitPrice = 90m,
            GrossAmount = 200m, LineDiscount = 20m, NetAmount = 180m, ProductNameSnapshot = variant.Product.Name,
            VariantLabelSnapshot = variant.DisplayName, MinimumUnitPriceSnapshot = 80m, ReturnAllowed = true,
        };
        db.SaleInvoiceLines.Add(line);
        await db.SaveChangesAsync(token);

        var returned = new SaleReturn
        {
            Number = "SR-2026-0001", BranchId = branch.Id, ShiftId = shift.Id, PostedById = user.Id,
            OriginalInvoiceId = invoiceId, PostedAtUtc = now, CreatedAtUtc = now, GoodsRefund = 90m, TotalCredit = 90m, Reason = "Legacy return",
        };
        returned.Lines.Add(new SaleReturnLine
        {
            OriginalInvoiceId = invoiceId, OriginalSaleLineId = line.Id, Quantity = 1,
            NetRefund = 90m, Disposition = SaleReturnDisposition.Sellable, Reason = "Legacy return",
        });
        db.SaleReturns.Add(returned);
        await db.SaveChangesAsync(token);
        return invoiceId;
    }
}
