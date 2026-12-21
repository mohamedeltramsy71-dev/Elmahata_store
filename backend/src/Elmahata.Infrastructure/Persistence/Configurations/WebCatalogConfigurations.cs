using Elmahata.Domain.Branches;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebCatalogConfigurations :
    IEntityTypeConfiguration<WebCategory>,
    IEntityTypeConfiguration<WebListing>,
    IEntityTypeConfiguration<WebListingVariant>
{
    public void Configure(EntityTypeBuilder<WebCategory> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.Name).HasMaxLength(150);
        builder.Property(row => row.Slug).HasMaxLength(120);
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => new { row.BranchId, row.Slug }).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebCategory>().WithMany()
            .HasForeignKey(row => new { row.BranchId, row.ParentId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebListing> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.Slug).HasMaxLength(120);
        builder.Property(row => row.Title).HasMaxLength(200);
        builder.Property(row => row.Description).HasMaxLength(1000);
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => new { row.BranchId, row.ProductId }).IsUnique();
        builder.HasIndex(row => new { row.BranchId, row.Slug }).IsUnique();
        builder.HasOne(row => row.Product).WithMany().HasForeignKey(row => row.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(row => row.Category).WithMany()
            .HasForeignKey(row => new { row.BranchId, row.CategoryId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebListingVariant> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.HasIndex(row => new { row.BranchId, row.ListingId, row.VariantId }).IsUnique();
        builder.HasOne(row => row.Listing).WithMany(row => row.Variants)
            .HasForeignKey(row => new { row.BranchId, row.ListingId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(row => row.Variant).WithMany().HasForeignKey(row => row.VariantId).OnDelete(DeleteBehavior.Restrict);
    }
}
