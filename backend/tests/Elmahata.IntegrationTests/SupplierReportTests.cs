using Elmahata.Application.Purchasing;
using Elmahata.Application.Suppliers;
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
public class SupplierReportTests : DatabaseTest
{
    public SupplierReportTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Supplier_balances_and_purchases_reports_aggregate_invoices_returns_and_payments()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var seed = await SeedAsync(cancellationToken);

        await using var scope = CreateScope();
        var invoices = scope.ServiceProvider.GetRequiredService<PurchaseInvoiceService>();
        var returns = scope.ServiceProvider.GetRequiredService<PurchaseReturnService>();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
        var reports = scope.ServiceProvider.GetRequiredService<SupplierReportReader>();

        // Supplier A: Invoice 1000 (paid 300 at creation) -> Return 200 -> Balance = +500.
        var invA = await invoices.CreateAsync(
            new CreatePurchaseInvoiceRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierAId,
                PaidAtCreation = 300m,
                PaymentMethodId = seed.CashMethodId,
                Lines =
                [
                    new CreatePurchaseInvoiceLineRequest
                    {
                        VariantId = seed.VariantId,
                        Location = StockLocation.Goods,
                        Quantity = 10,
                        UnitCost = 100m,
                    },
                ],
            },
            cancellationToken);
        invA.IsSuccess.ShouldBeTrue();

        var retA = await returns.CreateAsync(
            new CreatePurchaseReturnRequest
            {
                PurchaseInvoiceId = invA.Value.Id,
                Reason = "تالف",
                Lines =
                [
                    new CreatePurchaseReturnLineRequest
                    {
                        PurchaseInvoiceLineId = invA.Value.Lines[0].Id,
                        Quantity = 2,
                    },
                ],
            },
            cancellationToken);
        retA.IsSuccess.ShouldBeTrue();

        // Supplier B: Advance payment 400 -> Balance = -400 (credit).
        var payB = await payments.CreateAsync(
            new CreateSupplierPaymentRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierBId,
                Direction = SupplierPaymentDirection.ToSupplier,
                PaymentMethodId = seed.CashMethodId,
                Amount = 400m,
                Notes = "دفعة مقدمة",
            },
            cancellationToken);
        payB.IsSuccess.ShouldBeTrue();

        var balancesResult = await reports.GetBalancesAsync(
            new SupplierBalancesReportQuery { BranchId = seed.BranchId, OnlyNonZero = true },
            cancellationToken);
        balancesResult.IsSuccess.ShouldBeTrue();
        var balances = balancesResult.Value;
        balances.Items.Count.ShouldBe(2);
        balances.TotalOwedToSuppliers.ShouldBe(500m);
        balances.TotalSupplierCredit.ShouldBe(400m);
        balances.NetBalance.ShouldBe(100m);

        var purchasesResult = await reports.GetPurchasesAsync(
            new PurchasesReportQuery { BranchId = seed.BranchId },
            cancellationToken);
        purchasesResult.IsSuccess.ShouldBeTrue();
        var purchases = purchasesResult.Value;
        purchases.InvoiceCount.ShouldBe(1);
        purchases.GrossPurchases.ShouldBe(1000m);
        purchases.PaidAtCreationTotal.ShouldBe(300m);
        purchases.ReturnCount.ShouldBe(1);
        purchases.TotalReturns.ShouldBe(200m);
        purchases.NetPurchases.ShouldBe(800m);
        purchases.TotalPaidToSuppliers.ShouldBe(700m); // 300 + 400
        purchases.TotalRefundedFromSuppliers.ShouldBe(0m);
        purchases.BySupplier.Count.ShouldBe(2);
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

        var category = new Category { Name = "كابلات" };
        var product = new Product { Name = "كابل تايب سي", Category = category, IsSerialTracked = false };
        var variant = new ProductVariant { Product = product, DisplayName = "كابل تايب سي", IsDefault = true, SalePrice = 150m, MinSalePrice = 120m };

        var supplierA = new Supplier { Kind = SupplierKind.Company, Name = "شركة ألفا" };
        var supplierB = new Supplier { Kind = SupplierKind.Company, Name = "شركة بيتا" };

        context.AddRange(category, product, variant, supplierA, supplierB);
        await context.SaveChangesAsync(cancellationToken);

        return new SeedData(branch.Id, cash.Id, variant.Id, supplierA.Id, supplierB.Id);
    }

    private sealed record SeedData(int BranchId, int CashMethodId, int VariantId, int SupplierAId, int SupplierBId);
}