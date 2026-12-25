using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class WebRefundConfiguration : IEntityTypeConfiguration<WebRefundPayment>,
    IEntityTypeConfiguration<WebRefusalBalance>
{
    public void Configure(EntityTypeBuilder<WebRefundPayment> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_WebRefundPayments_Amount",
            "[Amount] > 0 AND LEN([Reference]) > 0 AND [PaymentKey] <> '00000000-0000-0000-0000-000000000000'"));
        builder.Property(row => row.Reference).HasMaxLength(100).UseCollation("Latin1_General_100_BIN2");
        builder.HasIndex(row => row.PaymentKey).IsUnique();
        builder.HasIndex(row => row.MoneyTransactionId).IsUnique();
        builder.HasIndex(row => new { row.AccountId, row.Reference }).IsUnique().HasFilter("[ShiftId] IS NULL");
        builder.HasOne<WebRefundDue>().WithMany().HasForeignKey(row => new { row.BranchId, row.DueId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyTransaction>().WithMany().HasForeignKey(row => new { row.BranchId, row.MoneyTransactionId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyAccount>().WithMany().HasForeignKey(row => new { row.BranchId, row.AccountId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Shift>().WithMany().HasForeignKey(row => row.ShiftId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(row => row.ActorId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<WebRefusalBalance> builder)
    {
        builder.HasKey(row => row.ShipmentReturnId);
        builder.Property(row => row.ShipmentReturnId).ValueGeneratedNever();
        builder.ToTable(table => table.HasCheckConstraint("CK_WebRefusalBalances_Resolution",
            "[ChargeAmount] >= [AppliedFromPrepayment] AND [AppliedFromPrepayment] >= 0 " +
            "AND (([LateReceiptDueId] IS NULL AND [AppliedFromLateReceipt] = 0) " +
            "OR ([LateReceiptDueId] IS NOT NULL AND [ResolutionEventId] IS NOT NULL AND [AppliedFromLateReceipt] > 0 " +
            "AND [AppliedFromLateReceipt] = [ChargeAmount] - [AppliedFromPrepayment]))"));
        builder.HasIndex(row => row.ClosureEventId).IsUnique();
        builder.HasIndex(row => row.ResolutionEventId).IsUnique();
        builder.HasOne<ShipmentReturn>().WithMany().HasForeignKey(row => row.ShipmentReturnId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebOrder>().WithMany().HasForeignKey(row => new { row.BranchId, row.OrderId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebOrderEvent>().WithMany().HasForeignKey(row => row.ClosureEventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebOrderEvent>().WithMany().HasForeignKey(row => row.ResolutionEventId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<WebRefundDue>().WithMany().HasForeignKey(row => new { row.BranchId, row.LateReceiptDueId })
            .HasPrincipalKey(row => new { row.BranchId, row.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
