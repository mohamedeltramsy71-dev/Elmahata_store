using Elmahata.Domain.Imports;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class ImportConfigurations : IEntityTypeConfiguration<ImportBatch>
{
    public void Configure(EntityTypeBuilder<ImportBatch> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ImportBatches_Kind", "[Kind] = 1");
            table.HasCheckConstraint("CK_ImportBatches_Status", "[Status] BETWEEN 1 AND 4");
        });

        builder.Property(batch => batch.FileName).HasMaxLength(260);
        builder.Property(batch => batch.FileHash).HasMaxLength(64);

        // A file is applied once to a branch.
        builder.HasIndex(batch => new { batch.FileHash, batch.BranchId })
            .IsUnique()
            .HasFilter("[Status] = 2");

        builder.HasOne(batch => batch.Branch)
            .WithMany()
            .HasForeignKey(batch => batch.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
