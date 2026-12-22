using Elmahata.Domain.Identity;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebCorrectionConfiguration : IEntityTypeConfiguration<WebCorrection>,
    IEntityTypeConfiguration<WebReturnLine>, IEntityTypeConfiguration<WebReturnUnit>
{
    public void Configure(EntityTypeBuilder<WebCorrection> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebCorrections_Amounts",
            "[GoodsRefund] >= 0 AND [DeliveryFeeRefund] >= 0 AND (([DeliveryFeeRefund] = 0 AND [DeliveryRefundReason] IS NULL) OR ([DeliveryFeeRefund] > 0 AND LEN([DeliveryRefundReason]) > 0 AND [DeliveryRefundReason] IS NOT NULL))"));
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.HasIndex(row => new { row.OrderId, row.CorrectionKey }).IsUnique();
        builder.Property(row => row.RequestDigest).HasMaxLength(64).IsUnicode(false);
        builder.Property(row => row.Reason).HasMaxLength(300);
        builder.Property(row => row.DeliveryRefundReason).HasMaxLength(300);
        builder.HasOne<WebOrder>().WithMany().HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebFulfillment>().WithMany().HasForeignKey(row => new { row.BranchId, row.FulfillmentId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingOrder>().WithMany().HasForeignKey(row => new { row.ShippingOrderId, row.BranchId })
            .HasPrincipalKey(row => new { row.Id, row.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebReturnLine> builder)
    {
        builder.ToTable("WebReturnLines", table => table.HasCheckConstraint("CK_WebReturnLines_Amounts",
            "[Quantity] > 0 AND [Disposition] IN (1, 2) AND [NetRefund] >= 0 AND [RestoredCost] >= 0"));
        builder.HasIndex(row => new { row.CorrectionId, row.FulfillmentLineId, row.Disposition }).IsUnique();
        builder.Property(row => row.RestoredCost).HasPrecision(28, 4);
        builder.Property(row => row.Notes).HasMaxLength(500);
        builder.HasOne(row => row.Correction).WithMany(row => row.Lines).HasForeignKey(row => row.CorrectionId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebFulfillmentLine>().WithMany().HasForeignKey(row => row.FulfillmentLineId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebReturnUnit> builder)
    {
        builder.ToTable("WebReturnUnits");
        builder.HasIndex(row => row.FulfillmentUnitId).IsUnique();
        builder.HasOne(row => row.Line).WithMany(row => row.Units).HasForeignKey(row => row.ReturnLineId)
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebFulfillmentUnit>().WithMany().HasForeignKey(row => row.FulfillmentUnitId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
