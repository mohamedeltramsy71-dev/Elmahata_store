using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebReceiptConfiguration : IEntityTypeConfiguration<WebReceipt>, IEntityTypeConfiguration<WebRefundDue>
{
    public void Configure(EntityTypeBuilder<WebReceipt> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebReceipts_Amount", "[Amount] > 0"));
        builder.Property(row => row.NormalizedReference).HasMaxLength(100).UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(row => row.ProofId).IsUnique();
        builder.HasIndex(row => row.MoneyTransactionId).IsUnique();
        builder.HasIndex(row => new { row.WalletAccountId, row.NormalizedReference }).IsUnique();
        builder.HasOne<WebOrder>().WithMany().HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebPaymentProof>().WithMany().HasForeignKey(row => new { row.BranchId, row.ProofId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyAccount>().WithMany().HasForeignKey(row => row.WalletAccountId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyTransaction>().WithMany().HasForeignKey(row => new { row.BranchId, row.MoneyTransactionId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.VerifiedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebRefundDue> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebRefundDues_Amount", "[DueAmount] > 0"));
        builder.HasIndex(row => new { row.SourceEventId, row.ReasonKind }).IsUnique();
        builder.HasOne<WebOrder>().WithMany().HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebOrderEvent>().WithMany().HasForeignKey(row => row.SourceEventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebCorrection>().WithMany().HasForeignKey(row => new { row.BranchId, row.CorrectionId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
