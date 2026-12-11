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
public class PurchaseInvoiceTests : DatabaseTest
{
    public PurchaseInvoiceTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Create_purchase_invoice_with_regular_and_serial_items_and_partial_payment_updates_stock_and_ledger()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var seed = await SeedAsync(cancellationToken);

        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<PurchaseInvoiceService>();
        var reader = scope.ServiceProvider.GetRequiredService<PurchaseInvoiceReader>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var result = await service.CreateAsync(
            new CreatePurchaseInvoiceRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierId,
                SupplierInvoiceNo = "SUP-991",
                PaidAtCreation = 400m,
                PaymentMethodId = seed.CashMethodId,
                Lines =
                [
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.RegularVariantId,
                        Location = StockLocation.Goods,
                        Quantity = 5,
                        UnitCost = 100m,
                        NewSalePrice = 150m,
                        NewMinSalePrice = 130m,
                    },
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.SerialVariantId,
                        Location = StockLocation.Storage,
                        Quantity = 2,
                        UnitCost = 500m,
                        Units =
                        [
                            new CreatePurchaseInvoiceUnitRequest { Serial1 = "350000000000014", Condition = ProductUnitCondition.New },
                            new CreatePurchaseInvoiceUnitRequest { Serial1 = "350000000000022", Condition = ProductUnitCondition.Used, ConditionNotes = "نظيف" },
                        ],
                    },
                ],
            },
            cancellationToken);

        result.IsSuccess.ShouldBeTrue();
        var invoice = result.Value;
        invoice.Number.ShouldStartWith("P-");
        invoice.Total.ShouldBe(1500m);
        invoice.PaidAtCreation.ShouldBe(400m);
        invoice.SupplierPaymentId.ShouldNotBeNull();
        invoice.Lines.Count.ShouldBe(2);

        // Stock levels updated for both Goods and Storage.
        var goodsLevel = await context.StockLevels
            .IgnoreQueryFilters()
            .SingleAsync(x => x.BranchId == seed.BranchId && x.VariantId == seed.RegularVariantId, cancellationToken);
        goodsLevel.Quantity.ShouldBe(5);

        var storageLevel = await context.StorageLevels
            .IgnoreQueryFilters()
            .SingleAsync(x => x.BranchId == seed.BranchId && x.VariantId == seed.SerialVariantId, cancellationToken);
        storageLevel.Quantity.ShouldBe(2);

        // Serial units linked to PurchaseLineId.
        var serialLineId = invoice.Lines.Single(l => l.VariantId == seed.SerialVariantId).Id;
        var units = await context.ProductUnits
            .IgnoreQueryFilters()
            .Where(u => u.PurchaseLineId == serialLineId)
            .ToListAsync(cancellationToken);
        units.Count.ShouldBe(2);
        units.ShouldAllBe(u => u.Status == ProductUnitStatus.InStock && u.Location == StockLocation.Storage);

        // Sale prices updated on regular variant.
        var updatedVariant = await context.ProductVariants.SingleAsync(v => v.Id == seed.RegularVariantId, cancellationToken);
        updatedVariant.SalePrice.ShouldBe(150m);
        updatedVariant.MinSalePrice.ShouldBe(130m);

        // Supplier balance = 1500 - 400 = 1100.
        var balance = await context.SupplierBranchBalances
            .IgnoreQueryFilters()
            .SingleAsync(b => b.SupplierId == seed.SupplierId && b.BranchId == seed.BranchId, cancellationToken);
        balance.Balance.ShouldBe(1100m);

        var entries = await context.SupplierEntries
            .IgnoreQueryFilters()
            .Where(e => e.SupplierId == seed.SupplierId && e.BranchId == seed.BranchId)
            .OrderBy(e => e.Id)
            .ToListAsync(cancellationToken);
        entries.Count.ShouldBe(2);
        entries[0].Type.ShouldBe(SupplierEntryType.PurchaseInvoice);
        entries[0].Amount.ShouldBe(1500m);
        entries[1].Type.ShouldBe(SupplierEntryType.Payment);
        entries[1].Amount.ShouldBe(-400m);
        entries[1].BalanceAfter.ShouldBe(1100m);

        // Reader returns full details.
        var fetched = await reader.GetAsync(invoice.Id, cancellationToken);
        fetched.IsSuccess.ShouldBeTrue();
        fetched.Value.Number.ShouldBe(invoice.Number);
    }

    [Fact]
    public async Task Cancel_purchase_invoice_reverses_stock_serials_ledger_and_linked_payment()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var seed = await SeedAsync(cancellationToken);

        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<PurchaseInvoiceService>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var created = await service.CreateAsync(
            new CreatePurchaseInvoiceRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierId,
                PaidAtCreation = 300m,
                PaymentMethodId = seed.CashMethodId,
                Lines =
                [
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.RegularVariantId,
                        Location = StockLocation.Goods,
                        Quantity = 3,
                        UnitCost = 100m,
                    },
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.SerialVariantId,
                        Location = StockLocation.Goods,
                        Quantity = 1,
                        UnitCost = 700m,
                        Units = [new CreatePurchaseInvoiceUnitRequest { Serial1 = "350000000000014" }],
                    },
                ],
            },
            cancellationToken);
        created.IsSuccess.ShouldBeTrue();

        var cancelled = await service.CancelAsync(
            created.Value.Id,
            new CancelPurchaseInvoiceRequest { Reason = "خطأ في إدخال الفاتورة" },
            cancellationToken);
        cancelled.IsSuccess.ShouldBeTrue();
        cancelled.Value.Status.ShouldBe(PurchaseInvoiceStatus.Cancelled);

        // Second cancel is refused.
        var secondCancel = await service.CancelAsync(
            created.Value.Id,
            new CancelPurchaseInvoiceRequest { Reason = "محاولة ثانية" },
            cancellationToken);
        secondCancel.IsFailure.ShouldBeTrue();
        secondCancel.Error.Code.ShouldBe(ErrorCodes.PurchaseInvoiceAlreadyCancelled);

        // Stock back to zero.
        var goodsRegular = await context.StockLevels
            .IgnoreQueryFilters()
            .SingleAsync(x => x.BranchId == seed.BranchId && x.VariantId == seed.RegularVariantId, cancellationToken);
        goodsRegular.Quantity.ShouldBe(0);

        var goodsSerial = await context.StockLevels
            .IgnoreQueryFilters()
            .SingleAsync(x => x.BranchId == seed.BranchId && x.VariantId == seed.SerialVariantId, cancellationToken);
        goodsSerial.Quantity.ShouldBe(0);

        // Serial unit marked ReturnedToSupplier.
        var unit = await context.ProductUnits.IgnoreQueryFilters().SingleAsync(cancellationToken);
        unit.Status.ShouldBe(ProductUnitStatus.ReturnedToSupplier);

        // Linked payment voided.
        var payment = await context.SupplierPayments
            .IgnoreQueryFilters()
            .SingleAsync(p => p.Id == created.Value.SupplierPaymentId, cancellationToken);
        payment.Status.ShouldBe(SupplierPaymentStatus.Voided);

        // Supplier balance back to 0 (1000 - 300 - 1000 + 300 = 0).
        var balance = await context.SupplierBranchBalances
            .IgnoreQueryFilters()
            .SingleAsync(b => b.SupplierId == seed.SupplierId && b.BranchId == seed.BranchId, cancellationToken);
        balance.Balance.ShouldBe(0m);
    }

    [Fact]
    public async Task Cancel_is_blocked_when_a_serial_unit_is_no_longer_in_stock()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var seed = await SeedAsync(cancellationToken);

        await using var scope = CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<PurchaseInvoiceService>();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var created = await service.CreateAsync(
            new CreatePurchaseInvoiceRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierId,
                Lines =
                [
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.SerialVariantId,
                        Location = StockLocation.Goods,
                        Quantity = 1,
                        UnitCost = 600m,
                        Units = [new CreatePurchaseInvoiceUnitRequest { Serial1 = "350000000000014" }],
                    },
                ],
            },
            cancellationToken);
        created.IsSuccess.ShouldBeTrue();

        // Simulate unit being sold.
        var unit = await context.ProductUnits.IgnoreQueryFilters().SingleAsync(cancellationToken);
        unit.Status = ProductUnitStatus.Sold;
        await context.SaveChangesAsync(cancellationToken);

        var cancelled = await service.CancelAsync(
            created.Value.Id,
            new CancelPurchaseInvoiceRequest { Reason = "محاولة إلغاء بعد البيع" },
            cancellationToken);
        cancelled.IsFailure.ShouldBeTrue();
        cancelled.Error.Code.ShouldBe(ErrorCodes.PurchaseInvoiceUnitUnavailable);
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
        var regularProduct = new Product { Name = "جراب سيليكون", Category = category, IsSerialTracked = false };
        var regularVariant = new ProductVariant { Product = regularProduct, DisplayName = "جراب سيليكون", IsDefault = true, SalePrice = 120m, MinSalePrice = 100m };

        var serialProduct = new Product { Name = "هاتف ذكي", Category = category, IsSerialTracked = true };
        var serialVariant = new ProductVariant { Product = serialProduct, DisplayName = "هاتف ذكي", IsDefault = true, SalePrice = 1000m, MinSalePrice = 900m };

        var supplier = new Supplier { Kind = SupplierKind.Company, Name = "شركة المستقبل للتوريدات" };

        context.AddRange(category, regularProduct, regularVariant, serialProduct, serialVariant, supplier);
        await context.SaveChangesAsync(cancellationToken);

        return new SeedData(branch.Id, supplier.Id, cash.Id, regularVariant.Id, serialVariant.Id);
    }

    private sealed record SeedData(int BranchId, int SupplierId, int CashMethodId, int RegularVariantId, int SerialVariantId);
}