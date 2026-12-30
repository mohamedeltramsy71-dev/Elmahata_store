using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebMediaConfigurations : IEntityTypeConfiguration<WebMedia>, IEntityTypeConfiguration<WebProductImage>,
    IEntityTypeConfiguration<WebCatalogImageContent>, IEntityTypeConfiguration<WebCatalogImageVariant>,
    IEntityTypeConfiguration<WebPaymentProofContent>
{
    public void Configure(EntityTypeBuilder<WebMedia> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_WebMedia_Size", "[SizeBytes] BETWEEN 1 AND 5242880");
            table.HasCheckConstraint("CK_WebMedia_Owner", """
                ([Purpose] = 1 AND [OwnerAccountId] IS NULL AND [OwnerSessionId] IS NULL)
                OR ([Purpose] = 2 AND (
                    ([OwnerAccountId] IS NOT NULL AND [OwnerSessionId] IS NULL)
                    OR ([OwnerAccountId] IS NULL AND [OwnerSessionId] IS NOT NULL)))
                """);
        });
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.HasIndex(row => row.ObjectKey).IsUnique();
        builder.Property(row => row.ObjectKey).ValueGeneratedNever();
        builder.Property(row => row.ContentType).HasMaxLength(40);
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(row => row.OwnerAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebGuestSession>().WithMany().HasForeignKey(row => new { row.BranchId, row.OwnerSessionId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebProductImage> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.AltText).HasMaxLength(200);
        builder.HasIndex(row => row.MediaId).IsUnique();
        builder.HasIndex(row => new { row.BranchId, row.ListingId }).IsUnique()
            .HasFilter("[IsCover] = 1 AND [ListingVariantId] IS NULL");
        builder.HasIndex(row => new { row.BranchId, row.ListingId, row.ListingVariantId }).IsUnique()
            .HasFilter("[IsCover] = 1 AND [ListingVariantId] IS NOT NULL");
        builder.HasOne<WebListing>().WithMany().HasForeignKey(row => new { row.BranchId, row.ListingId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebListingVariant>().WithMany().HasForeignKey(row => new { row.BranchId, row.ListingId, row.ListingVariantId })
            .HasPrincipalKey(row => new { row.BranchId, row.ListingId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebMedia>().WithMany().HasForeignKey(row => new { row.BranchId, row.MediaId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebCatalogImageContent> builder)
    {
        builder.HasKey(row => row.MediaId);
        builder.HasOne(row => row.Media).WithOne().HasForeignKey<WebCatalogImageContent>(row => row.MediaId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebCatalogImageVariant> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_WebCatalogImageVariants_Width", "[Width] IN (320, 640, 1280)");
            table.HasCheckConstraint("CK_WebCatalogImageVariants_Height", "[Height] BETWEEN 1 AND 4096");
            table.HasCheckConstraint("CK_WebCatalogImageVariants_Bytes", "DATALENGTH([Bytes]) BETWEEN 1 AND 5242880");
        });
        builder.HasKey(row => new { row.MediaId, row.Width });
        builder.Property(row => row.ObjectKey).ValueGeneratedNever();
        builder.HasOne(row => row.Original).WithMany(row => row.Variants).HasForeignKey(row => row.MediaId)
            .OnDelete(DeleteBehavior.Cascade);
    }

    public void Configure(EntityTypeBuilder<WebPaymentProofContent> builder)
    {
        builder.HasKey(row => row.MediaId);
        builder.HasOne(row => row.Media).WithOne().HasForeignKey<WebPaymentProofContent>(row => row.MediaId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
