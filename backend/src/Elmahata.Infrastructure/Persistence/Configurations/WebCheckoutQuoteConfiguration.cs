using Elmahata.Domain.Customers;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebCheckoutQuoteConfiguration : IEntityTypeConfiguration<WebCheckoutQuote>
{
    public void Configure(EntityTypeBuilder<WebCheckoutQuote> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebCheckoutQuotes_Owner",
            "([AccountId] IS NOT NULL AND [GuestSessionId] IS NULL) OR ([AccountId] IS NULL AND [GuestSessionId] IS NOT NULL)"));
        builder.Property(row => row.Id).ValueGeneratedNever();
        builder.Property(row => row.CartVersion).HasMaxLength(8).IsFixedLength();
        builder.Property(row => row.AcceptedAtUtc).IsConcurrencyToken();
        builder.HasIndex(row => row.ExpiresAtUtc);
        builder.HasOne<WebOrder>().WithMany().HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebCart>().WithMany().HasForeignKey(row => new { row.BranchId, row.CartId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebGuestSession>().WithMany().HasForeignKey(row => new { row.BranchId, row.GuestSessionId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
