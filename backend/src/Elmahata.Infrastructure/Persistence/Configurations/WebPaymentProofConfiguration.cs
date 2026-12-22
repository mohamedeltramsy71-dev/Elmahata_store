using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebPaymentProofConfiguration : IEntityTypeConfiguration<WebPaymentProof>, IEntityTypeConfiguration<WebPaymentProofEvent>
{
    public void Configure(EntityTypeBuilder<WebPaymentProof> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebPaymentProofs_Amount", "[DeclaredAmount] > 0"));
        builder.HasAlternateKey(row => new { row.BranchId, row.Id });
        builder.Property(row => row.TransferReference).HasMaxLength(100);
        builder.Property(row => row.NormalizedReference).HasMaxLength(100).UseCollation("Latin1_General_100_BIN2");
        builder.Property(row => row.DecisionReason).HasMaxLength(500);
        builder.Property(row => row.RowVersion).IsRowVersion();
        builder.HasIndex(row => row.MediaId).IsUnique();
        builder.HasIndex(row => new { row.OrderId, row.DestinationWalletId, row.NormalizedReference })
            .HasFilter("[Status] = 1").IsUnique();
        builder.HasIndex(row => new { row.BranchId, row.Status, row.Id });
        builder.HasOne<WebOrder>().WithMany().HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebMedia>().WithMany().HasForeignKey(row => new { row.BranchId, row.MediaId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyAccount>().WithMany().HasForeignKey(row => row.DestinationWalletId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.ReviewedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebPaymentProofEvent> builder)
    {
        builder.Property(row => row.Reason).HasMaxLength(500);
        builder.HasIndex(row => new { row.ProofId, row.Status }).IsUnique();
        builder.HasOne<WebPaymentProof>().WithMany().HasForeignKey(row => new { row.BranchId, row.ProofId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.StaffId).OnDelete(DeleteBehavior.Restrict);
    }
}
