using Elmahata.Domain.Customers;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebCustomerConfigurations : IEntityTypeConfiguration<CustomerSignup>, IEntityTypeConfiguration<WebAddress>
{
    public void Configure(EntityTypeBuilder<CustomerSignup> builder)
    {
        builder.Property(row => row.Email).HasMaxLength(256);
        builder.Property(row => row.Phone).HasMaxLength(40).IsUnicode(false);
        builder.Property(row => row.EmailProofHash).HasMaxLength(200).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
        builder.Property(row => row.PhoneProofHash).HasMaxLength(200).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(row => row.EmailProofHash).IsUnique();
        builder.HasIndex(row => new { row.Email, row.ExpiresAtUtc });
        builder.HasIndex(row => new { row.Phone, row.ExpiresAtUtc });
    }

    public void Configure(EntityTypeBuilder<WebAddress> builder)
    {
        builder.Property(row => row.Label).HasMaxLength(80);
        builder.Property(row => row.RecipientName).HasMaxLength(200);
        builder.Property(row => row.Phone).HasMaxLength(40);
        builder.Property(row => row.WhatsApp).HasMaxLength(40);
        builder.Property(row => row.City).HasMaxLength(100);
        builder.Property(row => row.Address).HasMaxLength(400);
        builder.Property(row => row.PostalCode).HasMaxLength(20);
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => row.AccountId).IsUnique().HasFilter("[IsDefault] = 1 AND [DisabledAtUtc] IS NULL");
        builder.HasOne<CustomerAccount>().WithMany().HasForeignKey(row => row.AccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Governorate>().WithMany().HasForeignKey(row => row.GovernorateId).OnDelete(DeleteBehavior.Restrict);
    }
}
