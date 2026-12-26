using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebReviewConfiguration : IEntityTypeConfiguration<WebGuestGrant>,
    IEntityTypeConfiguration<WebPhoneChallenge>, IEntityTypeConfiguration<WebReview>
{
    public void Configure(EntityTypeBuilder<WebGuestGrant> builder)
    {
        builder.Property(row => row.TokenHash).HasMaxLength(64).IsUnicode(false);
        builder.HasIndex(row => row.TokenHash).IsUnique();
        builder.HasIndex(row => new { row.BranchId, row.OrderId, row.Purpose });
        Order(builder);
    }

    public void Configure(EntityTypeBuilder<WebPhoneChallenge> builder)
    {
        builder.Property(row => row.ProtectedCode).HasMaxLength(500);
        builder.HasIndex(row => new { row.BranchId, row.OrderId, row.CreatedAtUtc });
        Order(builder);
    }

    public void Configure(EntityTypeBuilder<WebReview> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebReviews_Ratings",
            "[Stars] BETWEEN 1 AND 5 AND ([ServiceStars] IS NULL OR [ServiceStars] BETWEEN 1 AND 5) " +
            "AND ([DeliveryStars] IS NULL OR [DeliveryStars] BETWEEN 1 AND 5) " +
            "AND ([ProductId] IS NULL OR ([ServiceStars] IS NULL AND [DeliveryStars] IS NULL))"));
        builder.Property(row => row.Comment).HasMaxLength(1000);
        builder.Property(row => row.Reason).HasMaxLength(300);
        builder.HasIndex(row => row.OrderId).IsUnique().HasFilter("[ProductId] IS NULL");
        builder.HasIndex(row => new { row.OrderId, row.ProductId }).IsUnique().HasFilter("[ProductId] IS NOT NULL");
        builder.HasIndex(row => new { row.BranchId, row.ProductId, row.HiddenAtUtc, row.Id });
        builder.HasOne<Product>().WithMany().HasForeignKey(row => row.ProductId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.HiddenById).OnDelete(DeleteBehavior.Restrict);
        Order(builder);
    }

    private static void Order<TEntity>(EntityTypeBuilder<TEntity> builder) where TEntity : class =>
        builder.HasOne<WebOrder>().WithMany().HasForeignKey("BranchId", "OrderId")
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
}
