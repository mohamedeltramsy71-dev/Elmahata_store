using Elmahata.Application.Common;
using Elmahata.Application.Purchasing;
using Elmahata.Application.Suppliers;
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
public class SupplierPaymentAndAccountTests : DatabaseTest
{
    public SupplierPaymentAndAccountTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Create_and_void_supplier_payments_both_directions_keep_branch_balance_consistent()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var seed = await SeedAsync(cancellationToken);

        await using var scope = CreateScope();
        var payments = scope.ServiceProvider.GetRequiredService<SupplierPaymentService>();
        var paymentReader = scope.ServiceProvider.GetRequiredService<SupplierPaymentReader>();
        var accountReader = scope.ServiceProvider.GetRequiredService<SupplierAccountReader>();

        // Pay 600 to supplier -> balance becomes -600.
        var toSupplier = await payments.CreateAsync(
            new CreateSupplierPaymentRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierId,
                Direction = SupplierPaymentDirection.ToSupplier,
                PaymentMethodId = seed.CashMethodId,
                Amount = 600m,
                Reference = "REC-101",
                Notes = "دفعة تحت الحساب",
            },
            cancellationToken);
        toSupplier.IsSuccess.ShouldBeTrue();
        toSupplier.Value.Number.ShouldStartWith("SP-");

        // Receive 200 refund from supplier -> balance becomes -400.
        var fromSupplier = await payments.CreateAsync(
            new CreateSupplierPaymentRequest
            {
                BranchId = seed.BranchId,
                SupplierId = seed.SupplierId,
                Direction = SupplierPaymentDirection.FromSupplier,
                PaymentMethodId = seed.CashMethodId,
                Amount = 200m,
                Notes = "استرداد نقدي",
            },
            cancellationToken);
        fromSupplier.IsSuccess.ShouldBeTrue();

        var midStatement = await accountReader.GetStatementAsync(
            seed.SupplierId,
            new SupplierStatementQuery { BranchId = seed.BranchId },
            cancellationToken);
        midStatement.IsSuccess.ShouldBeTrue();
        midStatement.Value.CurrentBalance.ShouldBe(-400m);
        midStatement.Value.PeriodAdditions.ShouldBe(200m);
        midStatement.Value.PeriodReductions.ShouldBe(600m);

        // Void the 600 payment -> balance becomes +200.
        var voidedTo = await payments.VoidAsync(
            toSupplier.Value.Id,
            new VoidSupplierPaymentRequest { Reason = "خطأ في المبلغ" },
            cancellationToken);
        voidedTo.IsSuccess.ShouldBeTrue();
        voidedTo.Value.Status.ShouldBe(SupplierPaymentStatus.Voided);

        // Double-void is refused.
        var secondVoid = await payments.VoidAsync(
            toSupplier.Value.Id,
            new VoidSupplierPaymentRequest { Reason = "محاولة ثانية" },
            cancellationToken);
        secondVoid.IsFailure.ShouldBeTrue();
        secondVoid.Error.Code.ShouldBe(ErrorCodes.SupplierPaymentAlreadyVoided);

        // Void the 200 refund -> balance returns to 0.
        var voidedFrom = await payments.VoidAsync(
            fromSupplier.Value.Id,
            new VoidSupplierPaymentRequest { Reason = "إلغاء الاسترداد" },
            cancellationToken);
        voidedFrom.IsSuccess.ShouldBeTrue();

        var finalStatement = await accountReader.GetStatementAsync(
            seed.SupplierId,
            new SupplierStatementQuery { BranchId = seed.BranchId },
            cancellationToken);
        finalStatement.IsSuccess.ShouldBeTrue();
        finalStatement.Value.CurrentBalance.ShouldBe(0m);
        finalStatement.Value.Entries.TotalCount.ShouldBe(4);

        // Reader list and get work.
        var list = await paymentReader.ListAsync(
            new SupplierPaymentListQuery { SupplierId = seed.SupplierId },
            cancellationToken);
        list.IsSuccess.ShouldBeTrue();
        list.Value.TotalCount.ShouldBe(2);
    }

    [Fact]
    public async Task Opening_balance_and_manual_adjustments_update_balance_and_period_statement()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var seed = await SeedAsync(cancellationToken);

        await using var scope = CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<SupplierAccountService>();
        var reader = scope.ServiceProvider.GetRequiredService<SupplierAccountReader>();

        // Zero amount is rejected.
        var zero = await accounts.AdjustAsync(
            seed.SupplierId,
            new SupplierAccountAdjustmentRequest
            {
                BranchId = seed.BranchId,
                Amount = 0m,
                Reason = "صفر",
            },
            cancellationToken);
        zero.IsFailure.ShouldBeTrue();
        zero.Error.Code.ShouldBe(ErrorCodes.SupplierAdjustmentAmountZero);

        // Record opening balance of +1000 at T0.
        var t0 = Factory.Clock.UtcNow;
        var opening = await accounts.AdjustAsync(
            seed.SupplierId,
            new SupplierAccountAdjustmentRequest
            {
                BranchId = seed.BranchId,
                Amount = 1000m,
                IsOpeningBalance = true,
                Reason = "رصيد افتتاحي من النظام القديم",
            },
            cancellationToken);
        opening.IsSuccess.ShouldBeTrue();
        opening.Value.Type.ShouldBe(SupplierEntryType.OpeningBalance);
        opening.Value.BalanceAfter.ShouldBe(1000m);

        // Advance clock and apply a -250 discount adjustment.
        Factory.Clock.Advance(TimeSpan.FromHours(2));
        var cutoff = t0.AddHours(1);

        var adjustment = await accounts.AdjustAsync(
            seed.SupplierId,
            new SupplierAccountAdjustmentRequest
            {
                BranchId = seed.BranchId,
                Amount = -250m,
                Reason = "خصم مكتسب من المورد",
            },
            cancellationToken);
        adjustment.IsSuccess.ShouldBeTrue();
        adjustment.Value.Type.ShouldBe(SupplierEntryType.Adjustment);
        adjustment.Value.BalanceAfter.ShouldBe(750m);

        // Statement starting after opening balance carries 1000 as OpeningBalance.
        var periodStatement = await reader.GetStatementAsync(
            seed.SupplierId,
            new SupplierStatementQuery { BranchId = seed.BranchId, FromUtc = cutoff },
            cancellationToken);
        periodStatement.IsSuccess.ShouldBeTrue();
        periodStatement.Value.OpeningBalance.ShouldBe(1000m);
        periodStatement.Value.PeriodAdditions.ShouldBe(0m);
        periodStatement.Value.PeriodReductions.ShouldBe(250m);
        periodStatement.Value.CurrentBalance.ShouldBe(750m);
        periodStatement.Value.Entries.TotalCount.ShouldBe(1);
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

        var supplier = new Supplier { Kind = SupplierKind.Company, Name = "شركة الوفاء للتجارة" };
        context.Suppliers.Add(supplier);
        await context.SaveChangesAsync(cancellationToken);

        return new SeedData(branch.Id, supplier.Id, cash.Id);
    }

    private sealed record SeedData(int BranchId, int SupplierId, int CashMethodId);
}