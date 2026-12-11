using Elmahata.Application.Common;
using Elmahata.Application.Purchasing;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Suppliers;
using Elmahata.Infrastructure;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class PurchaseReturnTests : DatabaseTest
{
    public PurchaseReturnTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Partial_purchase_return_with_serial_and_cash_refund_updates_stock_ledger_and_blocks_invoice_cancel()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var seed = await SeedAsync(cancellationToken);

        await using var scope = CreateScope();
        var invoices = scope.ServiceProvider.GetRequiredService<PurchaseInvoiceService>();
        var returns = scope.ServiceProvider.GetRequiredService<PurchaseReturnService>();
        var reader = scope.ServiceProvider.GetRequiredService<PurchaseReturnReader>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        // Create purchase invoice: 5 * 100 (regular) + 2 * 500 (serial) = 1500.
        var createdInvoice = await invoices.CreateAsync(
            new CreatePurchaseInvoiceRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierId,
                Lines =
                [
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.RegularVariantId,
                        Location = StockLocation.Goods,
                        Quantity = 5,
                        UnitCost = 100m,
                    },
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.SerialVariantId,
                        Location = StockLocation.Goods,
                        Quantity = 2,
                        UnitCost = 500m,
                        Units =
                        [
                            new CreatePurchaseInvoiceUnitRequest { Serial1 = "350000000000014" },
                            new CreatePurchaseInvoiceUnitRequest { Serial1 = "350000000000022" },
                        ],
                    },
                ],
            },
            cancellationToken);
        createdInvoice.IsSuccess.ShouldBeTrue();

        var regularLine = createdInvoice.Value.Lines.Single(l => l.VariantId == seed.RegularVariantId);
        var serialLine = createdInvoice.Value.Lines.Single(l => l.VariantId == seed.SerialVariantId);

        var serialUnits = await context.ProductUnits
            .IgnoreQueryFilters()
            .Where(u => u.PurchaseLineId == serialLine.Id)
            .OrderBy(u => u.Id)
            .ToListAsync(cancellationToken);
        serialUnits.Count.ShouldBe(2);

        // Return 2 regular (200) + 1 serial (500) = 700, with 200 immediate cash refund from supplier.
        var createdReturn = await returns.CreateAsync(
            new CreatePurchaseReturnRequest
            {
                PurchaseInvoiceId = createdInvoice.Value.Id,
                Reason = "بضاعة تالفة",
                RefundAmount = 200m,
                PaymentMethodId = seed.CashMethodId,
                Lines =
                [
                    new CreatePurchaseReturnLineRequest
                    {
                        PurchaseInvoiceLineId = regularLine.Id,
                        Quantity = 2,
                    },
                    new CreatePurchaseReturnLineRequest
                    {
                        PurchaseInvoiceLineId = serialLine.Id,
                        Quantity = 1,
                        ProductUnitIds = [serialUnits[0].Id],
                    },
                ],
            },
            cancellationToken);

        createdReturn.IsSuccess.ShouldBeTrue();
        var ret = createdReturn.Value;
        ret.Number.ShouldNotBeNullOrWhiteSpace();
        ret.Number.ShouldNotStartWith("TMP-");
        ret.Total.ShouldBe(700m);
        ret.RefundAmount.ShouldBe(200m);
        ret.RefundPaymentId.ShouldNotBeNull();
        ret.Lines.Count.ShouldBe(2);

        // Stock decremented: regular 5 -> 3, serial 2 -> 1.
        var regularStock = await context.StockLevels
            .IgnoreQueryFilters()
            .SingleAsync(x => x.BranchId == seed.BranchId && x.VariantId == seed.RegularVariantId, cancellationToken);
        regularStock.Quantity.ShouldBe(3);

        var serialStock = await context.StockLevels
            .IgnoreQueryFilters()
            .SingleAsync(x => x.BranchId == seed.BranchId && x.VariantId == seed.SerialVariantId, cancellationToken);
        serialStock.Quantity.ShouldBe(1);

        // Returned serial unit marked ReturnedToSupplier, other stays InStock.
        var reloadedUnits = await context.ProductUnits
            .IgnoreQueryFilters()
            .Where(u => u.PurchaseLineId == serialLine.Id)
            .OrderBy(u => u.Id)
            .ToListAsync(cancellationToken);
        reloadedUnits[0].Status.ShouldBe(ProductUnitStatus.ReturnedToSupplier);
        reloadedUnits[1].Status.ShouldBe(ProductUnitStatus.InStock);

        // Supplier balance: +1500 (invoice) - 700 (return) + 200 (cash refund from supplier) = 1000.
        var balance = await context.SupplierBranchBalances
            .IgnoreQueryFilters()
            .SingleAsync(b => b.SupplierId == seed.SupplierId && b.BranchId == seed.BranchId, cancellationToken);
        balance.Balance.ShouldBe(1000m);

        // Invoice cancellation is now blocked because it has returns.
        var cancelAttempt = await invoices.CancelAsync(
            createdInvoice.Value.Id,
            new CancelPurchaseInvoiceRequest { Reason = "محاولة إلغاء بعد المرتجع" },
            cancellationToken);
        cancelAttempt.IsFailure.ShouldBeTrue();
        cancelAttempt.Error.Code.ShouldBe(ErrorCodes.PurchaseInvoiceHasReturns);

        // Exceeding remaining returnable quantity is rejected (only 3 regular left).
        var exceedAttempt = await returns.CreateAsync(
            new CreatePurchaseReturnRequest
            {
                PurchaseInvoiceId = createdInvoice.Value.Id,
                Reason = "كمية زائدة",
                Lines =
                [
                    new CreatePurchaseReturnLineRequest
                    {
                        PurchaseInvoiceLineId = regularLine.Id,
                        Quantity = 4,
                    },
                ],
            },
            cancellationToken);
        exceedAttempt.IsFailure.ShouldBeTrue();
        exceedAttempt.Error.Code.ShouldBe(ErrorCodes.PurchaseReturnQuantityExceeded);

        // Reader returns details and list.
        var fetched = await reader.GetAsync(ret.Id, cancellationToken);
        fetched.IsSuccess.ShouldBeTrue();
        fetched.Value.Lines.Single(l => l.VariantId == seed.SerialVariantId).Units.Count.ShouldBe(1);

        var list = await reader.ListAsync(
            new PurchaseReturnListQuery { PurchaseInvoiceId = createdInvoice.Value.Id },
            cancellationToken);
        list.IsSuccess.ShouldBeTrue();
        list.Value.TotalCount.ShouldBe(1);
    }

    [Fact]
    public async Task Return_against_cancelled_invoice_is_rejected()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var seed = await SeedAsync(cancellationToken);

        await using var scope = CreateScope();
        var invoices = scope.ServiceProvider.GetRequiredService<PurchaseInvoiceService>();
        var returns = scope.ServiceProvider.GetRequiredService<PurchaseReturnService>();

        var createdInvoice = await invoices.CreateAsync(
            new CreatePurchaseInvoiceRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierId,
                Lines =
                [
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.RegularVariantId,
                        Location = StockLocation.Goods,
                        Quantity = 2,
                        UnitCost = 100m,
                    },
                ],
            },
            cancellationToken);
        createdInvoice.IsSuccess.ShouldBeTrue();

        var cancelled = await invoices.CancelAsync(
            createdInvoice.Value.Id,
            new CancelPurchaseInvoiceRequest { Reason = "إلغاء" },
            cancellationToken);
        cancelled.IsSuccess.ShouldBeTrue();

        var attempt = await returns.CreateAsync(
            new CreatePurchaseReturnRequest
            {
                PurchaseInvoiceId = createdInvoice.Value.Id,
                Reason = "مرتجع على فاتورة ملغاة",
                Lines =
                [
                    new CreatePurchaseReturnLineRequest
                    {
                        PurchaseInvoiceLineId = createdInvoice.Value.Lines[0].Id,
                        Quantity = 1,
                    },
                ],
            },
            cancellationToken);

        attempt.IsFailure.ShouldBeTrue();
        attempt.Error.Code.ShouldBe(ErrorCodes.PurchaseReturnInvoiceCancelled);
    }

    private async Task<SeedData> SeedAsync(CancellationToken cancellationToken)
    {
        await Factory.Services.InitializeDatabaseAsync(applyMigrations: false, requireOwner: true, cancellationToken);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var owner = await context.Users.SingleAsync(cancellationToken);
        var branch = await context.Branches.SingleAsync(cancellationToken);
        var cash = await context.PaymentMethods.SingleAsync(m => m.IsSystem, cancellationToken);

        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = owner.Id;
        Factory.CurrentUser.BranchId = null;
        Factory.CurrentUser.HasAllBranchAccess = true;

        var category = new Category { Name = "إكسسوارات" };
        var regularProduct = new Product { Name = "شاحن سريع", Category = category, IsSerialTracked = false };
        var regularVariant = new ProductVariant { Product = regularProduct, DisplayName = "شاحن سريع", IsDefault = true, SalePrice = 150m, MinSalePrice = 120m };

        var serialProduct = new Product { Name = "ساعة ذكية", Category = category, IsSerialTracked = true };
        var serialVariant = new ProductVariant { Product = serialProduct, DisplayName = "ساعة ذكية", IsDefault = true, SalePrice = 800m, MinSalePrice = 700m };

        var supplier = new Supplier { Kind = SupplierKind.Company, Name = "شركة الأمل للتوريدات" };

        context.AddRange(category, regularProduct, regularVariant, serialProduct, serialVariant, supplier);
        await context.SaveChangesAsync(cancellationToken);

        return new SeedData(branch.Id, supplier.Id, cash.Id, regularVariant.Id, serialVariant.Id);
    }

    private sealed record SeedData(int BranchId, int SupplierId, int CashMethodId, int RegularVariantId, int SerialVariantId);
}