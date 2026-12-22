using Elmahata.Domain.Branches;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebOrderConfiguration : IEntityTypeConfiguration<WebOrder>, IEntityTypeConfiguration<WebOrderAttempt>,
    IEntityTypeConfiguration<WebOrderLineSnapshot>, IEntityTypeConfiguration<WebOrderEvent>
{
    public void Configure(EntityTypeBuilder<WebOrder> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_WebOrders_Owner",
                "([AccountId] IS NOT NULL AND [GuestSessionId] IS NULL AND [SubmitPrincipalKind] = 1 AND [SubmitPrincipalKey] = [AccountId]) OR " +
                "([AccountId] IS NULL AND [GuestSessionId] IS NOT NULL AND [SubmitPrincipalKind] = 2 AND [SubmitPrincipalKey] = [GuestSessionId])");
            table.HasCheckConstraint("CK_WebOrders_Hold", "[HoldMinutesSnapshot] > 0 AND [ExpiresAtUtc] > [SubmittedAtUtc]");
        });
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.Number).HasMaxLength(64);
        builder.Property(row => row.SubmitKey).HasMaxLength(100).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => row.PublicId).IsUnique();
        builder.HasIndex(row => new { row.BranchId, row.Number }).IsUnique();
        builder.HasIndex(row => new { row.BranchId, row.SubmitPrincipalKind, row.SubmitPrincipalKey, row.SubmitKey }).IsUnique();
        builder.HasIndex(row => new { row.Status, row.ExpiresAtUtc });
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Customer>().WithMany().HasForeignKey(row => row.CustomerId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebGuestSession>().WithMany().HasForeignKey(row => new { row.BranchId, row.GuestSessionId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebOrderAttempt> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.HasIndex(row => new { row.OrderId, row.AttemptNo }).IsUnique();
        builder.HasIndex(row => row.OrderId).HasFilter("[IsCurrent] = 1").IsUnique();
        builder.HasIndex(row => row.WebOrderKey).IsUnique();
        builder.HasIndex(row => row.PriceDocumentId).IsUnique();
        builder.HasIndex(row => row.AcceptedQuoteId).IsUnique();
        builder.Property(row => row.QuoteFingerprint).HasMaxLength(128).IsUnicode(false);
        builder.HasOne<WebOrder>().WithMany(row => row.Attempts).HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PriceDocument>().WithMany().HasForeignKey(row => row.PriceDocumentId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebCheckoutQuote>().WithMany().HasForeignKey(row => row.AcceptedQuoteId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingRate>().WithMany().HasForeignKey(row => row.RateId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebOrderLineSnapshot> builder)
    {
        builder.HasIndex(row => row.PriceLineId).IsUnique();
        builder.Property(row => row.ProductName).HasMaxLength(200);
        builder.Property(row => row.VariantLabel).HasMaxLength(200);
        builder.Property(row => row.Sku).HasMaxLength(100);
        builder.HasOne<WebOrderAttempt>().WithMany(row => row.Lines).HasForeignKey(row => new { row.BranchId, row.AttemptId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<PriceLine>().WithMany().HasForeignKey(row => row.PriceLineId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebListingVariant>().WithMany().HasForeignKey(row => new { row.BranchId, row.ListingVariantId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebOrderEvent> builder)
    {
        builder.Property(row => row.EventKey).HasMaxLength(100);
        builder.Property(row => row.Kind).HasMaxLength(60);
        builder.Property(row => row.Reason).HasMaxLength(500);
        builder.HasIndex(row => new { row.OrderId, row.EventKey }).IsUnique();
        builder.HasOne<WebOrder>().WithMany(row => row.Events).HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
