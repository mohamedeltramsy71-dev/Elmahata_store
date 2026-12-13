using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class PromotionConfigurations :
    IEntityTypeConfiguration<Promotion>,
    IEntityTypeConfiguration<PromotionVersion>,
    IEntityTypeConfiguration<PromotionTarget>,
    IEntityTypeConfiguration<PromotionBasketTier>,
    IEntityTypeConfiguration<Coupon>,
    IEntityTypeConfiguration<CouponVersion>,
    IEntityTypeConfiguration<CouponDistribution>,
    IEntityTypeConfiguration<CouponRecipient>,
    IEntityTypeConfiguration<PriceDocument>,
    IEntityTypeConfiguration<PriceLine>,
    IEntityTypeConfiguration<DiscountAllocation>,
    IEntityTypeConfiguration<BenefitUse>,
    IEntityTypeConfiguration<BenefitEvent>,
    IEntityTypeConfiguration<WebBenefitReservation>,
    IEntityTypeConfiguration<WebPriceReturn>
{
    private const string VersionPeriod = """
        [VersionNo] > 0 AND [StartsAtUtc] < [EndsAtUtc]
        AND ([PublishedAtUtc] IS NULL OR [PublishedAtUtc] >= [CreatedAtUtc])
        AND ([SupersededAtUtc] IS NULL OR ([PublishedAtUtc] IS NOT NULL AND [SupersededAtUtc] >= [PublishedAtUtc]))
        """;
    private const string OfferValue =
        "(([Mode] = 1 AND [Value] > 0 AND [Value] <= 100) OR ([Mode] = 2 AND [Value] >= 0))";

    public void Configure(EntityTypeBuilder<WebBenefitReservation> builder)
    {
        builder.ToTable("WebBenefitReservations", table =>
            table.HasCheckConstraint("CK_WebBenefitReservations_Status", "[Status] BETWEEN 1 AND 4"));
        builder.HasKey(row => row.PriceDocumentId);
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => new { row.Status, row.ExpiresAtUtc });
        builder.HasOne(row => row.Document).WithOne().HasForeignKey<WebBenefitReservation>(row => row.PriceDocumentId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebPriceReturn> builder)
    {
        builder.ToTable("WebPriceReturns", table => table.HasCheckConstraint("CK_WebPriceReturns_Quantity",
            "[Quantity] >= 0 AND LEN([EventKey]) > 0"));
        builder.HasKey(row => new { row.PriceLineId, row.EventKey });
        builder.Property(row => row.EventKey).HasMaxLength(100);
        builder.HasIndex(row => row.OccurredAtUtc);
        builder.HasOne(row => row.Line).WithMany().HasForeignKey(row => row.PriceLineId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Promotion> builder)
    {
        builder.ToTable("Promotions", table => table.HasCheckConstraint("CK_Promotions_Scope",
            "[Channel] IN (1, 2) AND [Status] IN (1, 2, 3) AND ([Kind] = 1 OR ([Kind] = 2 AND [Channel] = 2))"));
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.Channel, x.BranchId, x.Status });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PromotionVersion> builder)
    {
        builder.ToTable("PromotionVersions", table =>
        {
            table.HasCheckConstraint("CK_PromotionVersions_Period", VersionPeriod);
            table.HasCheckConstraint("CK_PromotionVersions_Terms",
                "LEN([Name]) > 0 AND [DisplayPeriod] BETWEEN 1 AND 5 AND ([CustomerLimit] IS NULL OR [CustomerLimit] > 0)");
        });
        builder.Property(x => x.Name).HasMaxLength(160);
        builder.HasIndex(x => new { x.PromotionId, x.VersionNo }).IsUnique();
        builder.HasIndex(x => new { x.PromotionId, x.StartsAtUtc, x.EndsAtUtc });
        builder.HasOne(x => x.Promotion).WithMany().HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PromotionTarget> builder)
    {
        builder.ToTable("PromotionTargets", table => table.HasCheckConstraint("CK_PromotionTargets_Offer",
            $"([Mode] IS NULL AND [Value] IS NULL) OR ([Mode] IS NOT NULL AND [Value] IS NOT NULL AND {OfferValue})"));
        builder.HasKey(x => new { x.VersionId, x.VariantId });
        builder.HasOne(x => x.Version).WithMany().HasForeignKey(x => x.VersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariant>().WithMany().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PromotionBasketTier> builder)
    {
        builder.ToTable("BasketTiers", table => table.HasCheckConstraint("CK_BasketTiers_Offer", $"[Threshold] > 0 AND {OfferValue}"));
        builder.HasIndex(x => new { x.VersionId, x.Threshold }).IsUnique();
        builder.HasOne(x => x.Version).WithMany().HasForeignKey(x => x.VersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariant>().WithMany().HasForeignKey(x => x.ExtraVariantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Coupon> builder)
    {
        builder.ToTable("Coupons", table => table.HasCheckConstraint("CK_Coupons_Terms",
            "LEN([NormalizedCode]) > 0 AND [Status] BETWEEN 1 AND 3"));
        builder.Property(x => x.NormalizedCode).HasMaxLength(80);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => x.NormalizedCode).IsUnique();
    }

    public void Configure(EntityTypeBuilder<CouponVersion> builder)
    {
        builder.ToTable("CouponVersions", table =>
        {
            table.HasCheckConstraint("CK_CouponVersions_Period", VersionPeriod);
            table.HasCheckConstraint("CK_CouponVersions_Terms", """
                [Mode] IN (1, 2) AND [Value] > 0 AND ([Mode] = 1 OR [Value] <= 100) AND [Audience] IN (1, 2)
                AND ([MaxDiscount] IS NULL OR [MaxDiscount] > 0) AND ([MaxUsers] IS NULL OR [MaxUsers] > 0)
                """);
        });
        builder.Property(x => x.AllowOnDiscountedItems).HasDefaultValue(false);
        builder.HasIndex(x => new { x.CouponId, x.VersionNo }).IsUnique();
        builder.HasOne<Coupon>().WithMany().HasForeignKey(x => x.CouponId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CouponDistribution> builder)
    {
        builder.ToTable("CouponDistributions", table => table.HasCheckConstraint("CK_CouponDistributions_Terms",
            "[SelectionMode] IN (1, 2) AND [RequestedCount] > 0 AND LEN([RequestKey]) > 0"));
        builder.Property(x => x.RequestKey).HasMaxLength(120);
        builder.HasIndex(x => new { x.CouponId, x.RequestKey }).IsUnique();
        builder.HasOne<CouponVersion>().WithMany().HasForeignKey(x => new { x.CouponId, x.CouponVersionId })
            .HasPrincipalKey(x => new { x.CouponId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CouponRecipient> builder)
    {
        builder.ToTable("CouponRecipients");
        builder.HasKey(x => new { x.CouponId, x.AccountId });
        builder.HasIndex(x => new { x.AccountId, x.CouponId });
        builder.HasOne<CouponDistribution>().WithMany().HasForeignKey(x => new { x.CouponId, x.DistributionId })
            .HasPrincipalKey(x => new { x.CouponId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PriceDocument> builder)
    {
        builder.ToTable("PriceDocuments", table =>
        {
            table.HasCheckConstraint("CK_PriceDocuments_Source", """
                ([Channel] = 1 AND [SaleInvoiceId] IS NOT NULL AND [WebOrderKey] IS NULL AND [AccountId] IS NULL)
                OR ([Channel] = 2 AND [SaleInvoiceId] IS NULL AND [WebOrderKey] IS NOT NULL
                    AND [WebOrderKey] <> '00000000-0000-0000-0000-000000000000' AND ([AccountId] IS NULL OR [CustomerId] IS NOT NULL))
                """);
            table.HasCheckConstraint("CK_PriceDocuments_Totals",
                "[GoodsNet] >= 0 AND [GoodsGross] >= [GoodsNet] AND [DeliveryFee] >= 0 AND [Total] = [GoodsNet] + [DeliveryFee]");
            table.HasCheckConstraint("CK_PriceDocuments_Fingerprint", "LEN([QuoteFingerprint]) = 64");
        });
        builder.Property(x => x.QuoteFingerprint).IsUnicode(false).HasMaxLength(64);
        builder.HasIndex(x => x.SaleInvoiceId).IsUnique().HasFilter("[SaleInvoiceId] IS NOT NULL");
        builder.HasIndex(x => x.WebOrderKey).IsUnique().HasFilter("[WebOrderKey] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.PricedAtUtc });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaleInvoice>().WithMany().HasForeignKey(x => new { x.SaleInvoiceId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(x => new { x.AccountId, x.CustomerId })
            .HasPrincipalKey(x => new { x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<PriceLine> builder)
    {
        builder.ToTable("PriceLines", table => table.HasCheckConstraint("CK_PriceLines_Amounts", """
            [LineNo] > 0 AND [Quantity] > 0 AND ([IsBasketExtra] = 0 OR ([Quantity] = 1 AND [SaleInvoiceLineId] IS NULL))
            AND [BaseUnitPrice] >= [ChargedUnitPrice] AND [ChargedUnitPrice] >= 0 AND [MinUnitPriceSnapshot] >= 0
            AND [NetAmount] BETWEEN 0 AND [ChargedUnitPrice] * [Quantity]
            """));
        builder.HasIndex(x => new { x.PriceDocumentId, x.LineNo }).IsUnique();
        builder.HasIndex(x => x.SaleInvoiceLineId).IsUnique().HasFilter("[SaleInvoiceLineId] IS NOT NULL");
        builder.HasOne(x => x.Document).WithMany().HasForeignKey(x => x.PriceDocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<SaleInvoiceLine>().WithMany().HasForeignKey(x => x.SaleInvoiceLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariant>().WithMany().HasForeignKey(x => x.VariantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<DiscountAllocation> builder)
    {
        builder.ToTable("DiscountAllocations", table =>
        {
            table.HasCheckConstraint("CK_DiscountAllocations_Amount", "[Amount] > 0 AND LEN([TitleSnapshot]) > 0");
            table.HasCheckConstraint("CK_DiscountAllocations_Source", """
                ([Source] IN (1, 2) AND [PromotionVersionId] IS NOT NULL AND [CouponVersionId] IS NULL
                    AND (([Source] = 1 AND [TierId] IS NULL) OR ([Source] = 2 AND [TierId] IS NOT NULL)))
                OR ([Source] IN (3, 4) AND [PromotionVersionId] IS NULL AND [CouponVersionId] IS NULL
                    AND [TierId] IS NULL AND [BenefitUseId] IS NULL)
                OR ([Source] = 5 AND [PromotionVersionId] IS NULL AND [CouponVersionId] IS NOT NULL
                    AND [TierId] IS NULL AND [BenefitUseId] IS NOT NULL)
                """);
        });
        builder.Property(x => x.TitleSnapshot).HasMaxLength(160);
        builder.HasIndex(x => x.PriceLineId, "IX_DiscountAllocations_OneAutomaticOffer")
            .IsUnique().HasFilter("[Source] IN (1, 2)");
        builder.HasOne(x => x.Line).WithMany().HasForeignKey(x => x.PriceLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PromotionVersion>().WithMany().HasForeignKey(x => x.PromotionVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PromotionBasketTier>().WithMany().HasForeignKey(x => new { x.PromotionVersionId, x.TierId })
            .HasPrincipalKey(x => new { x.VersionId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CouponVersion>().WithMany().HasForeignKey(x => x.CouponVersionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BenefitUse>().WithMany().HasForeignKey(x => x.BenefitUseId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<BenefitUse> builder)
    {
        builder.ToTable("BenefitUses", table =>
        {
            table.HasCheckConstraint("CK_BenefitUses_Source", """
                ([PromotionId] IS NOT NULL AND [CouponId] IS NULL AND [ReusedFromId] IS NULL)
                OR ([PromotionId] IS NULL AND [CouponId] IS NOT NULL AND [AccountId] IS NOT NULL
                    AND ([ReusedFromId] IS NULL OR [ReusedFromId] <> [Id]))
                """);
            table.HasCheckConstraint("CK_BenefitUses_State", """
                [Status] BETWEEN 1 AND 5 AND [UpdatedAtUtc] >= [CreatedAtUtc]
                AND ([ReservedUntilUtc] IS NULL OR [ReservedUntilUtc] > [CreatedAtUtc])
                AND ([Status] <> 1 OR [ReservedUntilUtc] IS NOT NULL) AND ([Status] <> 4 OR [CouponId] IS NOT NULL)
                """);
        });
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.PriceDocumentId, x.PromotionId }).IsUnique().HasFilter("[PromotionId] IS NOT NULL");
        builder.HasIndex(x => x.PriceDocumentId, "IX_BenefitUses_OneCouponPerDocument")
            .IsUnique().HasFilter("[CouponId] IS NOT NULL");
        builder.HasIndex(x => new { x.PromotionId, x.CustomerId, x.Status });
        builder.HasIndex(x => new { x.CouponId, x.AccountId, x.Status });
        builder.HasIndex(x => new { x.Status, x.ReservedUntilUtc });
        builder.HasOne(x => x.Document).WithMany().HasForeignKey(x => x.PriceDocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Promotion>().WithMany().HasForeignKey(x => x.PromotionId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Coupon>().WithMany().HasForeignKey(x => x.CouponId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(x => new { x.AccountId, x.CustomerId })
            .HasPrincipalKey(x => new { x.Id, x.CustomerId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<BenefitUse>().WithMany().HasForeignKey(x => x.ReusedFromId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<BenefitEvent> builder)
    {
        builder.ToTable("BenefitEvents", table => table.HasCheckConstraint("CK_BenefitEvents_State",
            "LEN([EventKey]) > 0 AND [ToStatus] BETWEEN 1 AND 5 AND ([FromStatus] IS NULL OR [FromStatus] BETWEEN 1 AND 5)"));
        builder.Property(x => x.EventKey).HasMaxLength(120);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.Property(x => x.CorrectionKey).HasMaxLength(120);
        builder.HasIndex(x => new { x.BenefitUseId, x.EventKey }).IsUnique();
        builder.HasOne(x => x.Use).WithMany().HasForeignKey(x => x.BenefitUseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }
}
