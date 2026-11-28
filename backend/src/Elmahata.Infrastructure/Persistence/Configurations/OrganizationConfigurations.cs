using Elmahata.Domain.Branches;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Settings;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class OrganizationConfigurations :
    IEntityTypeConfiguration<Branch>,
    IEntityTypeConfiguration<AppSetting>,
    IEntityTypeConfiguration<DocumentSequence>
{
    public void Configure(EntityTypeBuilder<Branch> builder)
    {
        builder.Property(branch => branch.Name).HasMaxLength(100);
        builder.Property(branch => branch.Address).HasMaxLength(300);
        builder.Property(branch => branch.Phone).HasMaxLength(20);

        builder.HasIndex(branch => branch.Name).IsUnique();
        builder.HasIndex(branch => branch.IsMain).IsUnique().HasFilter("[IsMain] = 1");
    }

    public void Configure(EntityTypeBuilder<AppSetting> builder)
    {
        builder.Property(setting => setting.Key).HasMaxLength(100);
        builder.Property(setting => setting.Value).HasMaxLength(2000);

        // No filter: a global key (null branch) must be unique too.
        builder.HasIndex(setting => new { setting.BranchId, setting.Key })
            .IsUnique()
            .HasFilter(null);

        builder.HasOne(setting => setting.Branch)
            .WithMany()
            .HasForeignKey(setting => setting.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<DocumentSequence> builder)
    {
        builder.Property(sequence => sequence.Prefix).HasMaxLength(10);
        builder.Property(sequence => sequence.RowVersion).IsRowVersion();

        builder.HasIndex(sequence => new { sequence.BranchId, sequence.DocType, sequence.Year })
            .IsUnique();

        builder.HasOne(sequence => sequence.Branch)
            .WithMany()
            .HasForeignKey(sequence => sequence.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
