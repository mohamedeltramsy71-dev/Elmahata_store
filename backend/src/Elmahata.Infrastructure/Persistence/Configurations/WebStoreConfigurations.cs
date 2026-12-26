using Elmahata.Domain.Branches;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebStoreConfigurations :
    IEntityTypeConfiguration<WebStoreSettings>,
    IEntityTypeConfiguration<WebDeliveryRoute>,
    IEntityTypeConfiguration<WebGuestSession>,
    IEntityTypeConfiguration<WebRequestKey>
{
    public void Configure(EntityTypeBuilder<WebStoreSettings> builder)
    {
        builder.Property(row => row.WhatsAppNumber).HasMaxLength(20);
        builder.Property(row => row.ContactMailbox).HasMaxLength(254);
        builder.ToTable("WebStoreSettings", table =>
            table.HasCheckConstraint("CK_WebStoreSettings_Hold", "[HoldMinutes] > 0"));
        builder.HasKey(row => row.BranchId);
        builder.Property(row => row.BranchId).ValueGeneratedNever();
        builder.Property(row => row.HoldMinutes).HasDefaultValue(1440);
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => row.Enabled).IsUnique().HasFilter("[Enabled] = 1");
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebDeliveryRoute> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => new { row.BranchId, row.GovernorateId }).IsUnique().HasFilter("[IsActive] = 1");
        builder.HasOne<WebStoreSettings>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingCompany>().WithMany().HasForeignKey(row => row.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Governorate>().WithMany().HasForeignKey(row => row.GovernorateId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebGuestSession> builder)
    {
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.SessionHash).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => row.SessionHash).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebRequestKey> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebRequestKeys_Identity",
            "[PrincipalKind] IN (1, 2) AND [PrincipalKey] > 0 AND " +
            "(([ResourceId] IS NULL AND [ResultCode] IS NULL) OR " +
            "([ResourceId] IS NOT NULL AND [ResultCode] IS NOT NULL AND [ResourceId] > 0 AND [ResultCode] BETWEEN 200 AND 299))"));
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.Operation).HasMaxLength(60).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
        builder.Property(row => row.ClientKey).HasMaxLength(100).IsUnicode(false).UseCollation("Latin1_General_100_BIN2");
        builder.Property(row => row.RequestDigest).HasMaxLength(64).IsUnicode(false).IsFixedLength();
        builder.HasIndex(row => new { row.BranchId, row.PrincipalKind, row.PrincipalKey, row.Operation, row.ClientKey }).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(row => row.BranchId).OnDelete(DeleteBehavior.Restrict);
    }
}
