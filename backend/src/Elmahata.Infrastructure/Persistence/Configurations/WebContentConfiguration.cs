using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebContentConfiguration : IEntityTypeConfiguration<WebPage>,
    IEntityTypeConfiguration<WebVideo>, IEntityTypeConfiguration<WebContactMessage>
{
    public void Configure(EntityTypeBuilder<WebPage> builder)
    {
        builder.Property(row => row.Slug).HasMaxLength(100);
        builder.Property(row => row.Title).HasMaxLength(200);
        builder.HasIndex(row => new { row.BranchId, row.Slug }).IsUnique();
        builder.ToTable(table => table.HasCheckConstraint("CK_WebPages_Rule",
            "[Rule] IN (1, 2, 3) AND [TakeCount] BETWEEN 1 AND 50 AND [SortOrder] >= 0"));
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebCategory>().WithMany().HasForeignKey(row => new { row.BranchId, row.CategoryId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Brand>().WithMany().HasForeignKey(row => row.BrandId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebProductImage>().WithMany().HasForeignKey(row => row.CoverImageId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebVideo> builder)
    {
        builder.Property(row => row.YouTubeId).HasMaxLength(11).IsUnicode(false);
        builder.HasIndex(row => new { row.BranchId, row.Position, row.SortOrder, row.Id });
        builder.ToTable(table => table.HasCheckConstraint("CK_WebVideos_Position",
            "[Position] IN (1, 2, 3) AND [SortOrder] >= 0 AND [DurationSeconds] BETWEEN 1 AND 600"));
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebContactMessage> builder)
    {
        builder.Property(row => row.SenderName).HasMaxLength(120);
        builder.Property(row => row.ReplyTo).HasMaxLength(254);
        builder.Property(row => row.Destination).HasMaxLength(254);
        builder.Property(row => row.Body).HasMaxLength(4000);
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => row.PublicId).IsUnique();
        builder.HasIndex(row => new { row.BranchId, row.Id });
        builder.ToTable(table => table.HasCheckConstraint("CK_WebContactMessages_Status",
            "[Status] IN (1, 2, 3) AND [Attempts] > 0 AND (([Status] = 2 AND [SentAtUtc] IS NOT NULL) OR ([Status] <> 2 AND [SentAtUtc] IS NULL))"));
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
