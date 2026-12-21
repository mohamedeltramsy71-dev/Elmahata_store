using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebCartConfigurations : IEntityTypeConfiguration<WebCart>,
    IEntityTypeConfiguration<WebCartItem>, IEntityTypeConfiguration<WebFavorite>
{
    public void Configure(EntityTypeBuilder<WebCart> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_WebCarts_Owner", """
                ([AccountId] IS NOT NULL AND [GuestSessionId] IS NULL)
                OR ([AccountId] IS NULL AND [GuestSessionId] IS NOT NULL)
                """);
            table.HasCheckConstraint("CK_WebCarts_Status", """
                ([Status] = 1 AND [MergedIntoCartId] IS NULL)
                OR ([Status] = 2 AND [GuestSessionId] IS NOT NULL AND [MergedIntoCartId] IS NOT NULL AND [MergedIntoCartId] <> [Id])
                """);
        });
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => new { row.BranchId, row.AccountId }).IsUnique()
            .HasFilter("[Status] = 1 AND [AccountId] IS NOT NULL");
        builder.HasIndex(row => new { row.BranchId, row.GuestSessionId }).IsUnique()
            .HasFilter("[Status] = 1 AND [GuestSessionId] IS NOT NULL");
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebGuestSession>().WithMany().HasForeignKey(row => new { row.BranchId, row.GuestSessionId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebCart>().WithMany().HasForeignKey(row => new { row.BranchId, row.MergedIntoCartId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebCartItem> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebCartItems_Quantity",
            "[Quantity] BETWEEN 1 AND 1000000 AND ([IsExtra] = 0 OR [Quantity] = 1)"));
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.HasIndex(row => new { row.BranchId, row.CartId, row.ListingVariantId, row.IsExtra }).IsUnique();
        builder.HasIndex(row => new { row.BranchId, row.CartId }).IsUnique().HasFilter("[IsExtra] = 1");
        builder.HasOne(row => row.Cart).WithMany(row => row.Items).HasForeignKey(row => new { row.BranchId, row.CartId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebListingVariant>().WithMany().HasForeignKey(row => new { row.BranchId, row.ListingVariantId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebFavorite> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.HasIndex(row => new { row.BranchId, row.AccountId, row.ListingId }).IsUnique();
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebListing>().WithMany().HasForeignKey(row => new { row.BranchId, row.ListingId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
