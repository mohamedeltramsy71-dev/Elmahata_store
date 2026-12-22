using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebFulfillmentConfiguration : IEntityTypeConfiguration<WebFulfillment>,
    IEntityTypeConfiguration<WebFulfillmentLine>, IEntityTypeConfiguration<WebFulfillmentUnit>
{
    public void Configure(EntityTypeBuilder<WebFulfillment> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.HasIndex(row => row.OrderId).IsUnique();
        builder.HasIndex(row => row.AttemptId).IsUnique();
        builder.HasIndex(row => row.ShippingOrderId).IsUnique();
        builder.HasOne<WebOrder>().WithMany().HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebOrderAttempt>().WithMany().HasForeignKey(row => new { row.BranchId, row.AttemptId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingOrder>().WithMany().HasForeignKey(row => row.ShippingOrderId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.ExecutedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebFulfillmentLine> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebFulfillmentLines_Amounts",
            "[Quantity] > 0 AND [NetAmount] >= 0 AND [TotalCost] >= 0"));
        builder.HasAlternateKey(row => new { row.BranchId, row.FulfillmentId, row.Id });
        builder.HasIndex(row => row.PriceLineId).IsUnique();
        builder.Property(row => row.TotalCost).HasPrecision(28, 4);
        builder.HasOne<WebFulfillment>().WithMany(row => row.Lines).HasForeignKey(row => new { row.BranchId, row.FulfillmentId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PriceLine>().WithMany().HasForeignKey(row => row.PriceLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductVariant>().WithMany().HasForeignKey(row => row.VariantId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebFulfillmentUnit> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebFulfillmentUnits_Amounts", "[ActualCost] >= 0 AND [NetShare] >= 0"));
        builder.HasIndex(row => new { row.FulfillmentId, row.ProductUnitId }).IsUnique();
        builder.Property(row => row.Serial1Snapshot).HasMaxLength(64);
        builder.Property(row => row.Serial2Snapshot).HasMaxLength(64);
        builder.Property(row => row.ActualCost).HasPrecision(18, 4);
        builder.HasOne<WebFulfillmentLine>().WithMany(row => row.Units)
            .HasForeignKey(row => new { row.BranchId, row.FulfillmentId, row.FulfillmentLineId })
            .HasPrincipalKey(row => new { row.BranchId, row.FulfillmentId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ProductUnit>().WithMany().HasForeignKey(row => row.ProductUnitId).OnDelete(DeleteBehavior.Restrict);
    }
}
