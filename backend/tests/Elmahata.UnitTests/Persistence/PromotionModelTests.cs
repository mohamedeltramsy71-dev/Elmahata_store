using Elmahata.Domain.Promotions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Shouldly;

namespace Elmahata.UnitTests.Persistence;

public sealed class PromotionModelTests
{
    [Fact]
    public void All_group_six_tables_and_concurrency_tokens_are_mapped()
    {
        using var db = TestDbContext.Create();
        var types = db.Model.GetEntityTypes().Where(type => type.ClrType.Namespace == typeof(Promotion).Namespace).ToArray();
        types.Select(type => type.GetTableName()).Order(StringComparer.Ordinal).ToArray().ShouldBe(
            ["BasketTiers", "BenefitEvents", "BenefitUses", "CouponDistributions", "CouponRecipients", "CouponVersions",
                "Coupons", "DiscountAllocations", "PriceDocuments", "PriceLines", "PromotionTargets", "PromotionVersions", "Promotions",
                "WebBenefitReservations", "WebPriceReturns"]);
        foreach (Type type in new[] { typeof(Promotion), typeof(Coupon), typeof(BenefitUse), typeof(WebBenefitReservation) })
        {
            db.Model.FindEntityType(type)!.FindProperty("RowVersion")!.IsConcurrencyToken.ShouldBeTrue();
        }

        db.Model.FindEntityType(typeof(BenefitEvent))!.GetQueryFilter().ShouldNotBeNull();
        db.Model.FindEntityType(typeof(DiscountAllocation))!.GetQueryFilter().ShouldNotBeNull();
    }

    [Fact]
    public void Migration_adds_group_six_storage_without_rewriting_sales_and_finance()
    {
        using var db = TestDbContext.Create();
        string sql = db.GetService<IMigrator>().GenerateScript("AddFinancePayrollSchema", "AddPromotionsAndCoupons");

        sql.ShouldContain("CREATE TABLE [BenefitEvents]");
        sql.ShouldContain("CREATE TABLE [PriceDocuments]");
        sql.ShouldContain("IX_BenefitUses_OneCouponPerDocument");
        sql.ShouldContain("IX_DiscountAllocations_OneAutomaticOffer");
        sql.ShouldContain("FK_CouponRecipients_CouponDistributions_CouponId_DistributionId");
        sql.ShouldNotContain("DROP TABLE");
        sql.ShouldNotContain("DROP INDEX");
        sql.ShouldNotContain("ALTER TABLE [SaleInvoices]");
        sql.ShouldNotContain("UPDATE [SaleInvoiceLines]");
        sql.ShouldNotContain("UPDATE [MoneyEntries]");
        sql.ShouldNotContain("INSERT INTO [PriceDocuments]");
    }
}
