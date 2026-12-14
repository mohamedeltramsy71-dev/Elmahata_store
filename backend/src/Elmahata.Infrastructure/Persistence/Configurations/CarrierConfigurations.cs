using Elmahata.Domain.Branches;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class CarrierConfigurations :
    IEntityTypeConfiguration<CarrierBranchBalance>,
    IEntityTypeConfiguration<CarrierEntry>,
    IEntityTypeConfiguration<CarrierSettlement>,
    IEntityTypeConfiguration<CarrierSettlementAllocation>
{
    public void Configure(EntityTypeBuilder<CarrierBranchBalance> builder)
    {
        builder.HasKey(x => new { x.CompanyId, x.BranchId });
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasOne<ShippingCompany>().WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CarrierEntry> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_CarrierEntries_Source", """
            (([Kind] = 1 AND [SignedAmount] > 0 OR [Kind] IN (2, 3) AND [SignedAmount] < 0)
                AND [ShippingEventId] IS NOT NULL AND [AllocationId] IS NULL AND [ReversalOfId] IS NULL)
            OR ([Kind] IN (4, 5) AND [SignedAmount] <> 0 AND [ShippingEventId] IS NULL AND [AllocationId] IS NOT NULL
                AND (([Kind] = 4 AND [ReversalOfId] IS NULL)
                    OR ([Kind] = 5 AND [ReversalOfId] IS NOT NULL AND [ReversalOfId] <> [Id])))
            """));
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => new { x.ShippingEventId, x.Kind }).IsUnique().HasFilter("[ShippingEventId] IS NOT NULL");
        builder.HasIndex(x => x.AllocationId).IsUnique().HasFilter("[AllocationId] IS NOT NULL");
        builder.HasIndex(x => x.ReversalOfId).IsUnique().HasFilter("[ReversalOfId] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.CompanyId, x.OccurredAtUtc, x.Id });
        builder.HasIndex(x => new { x.ShippingOrderId, x.Id });

        builder.HasOne<CarrierBranchBalance>().WithMany().HasForeignKey(x => new { x.CompanyId, x.BranchId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingOrder>().WithMany().HasForeignKey(x => new { x.ShippingOrderId, x.BranchId, x.CompanyId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingEvent>().WithMany().HasForeignKey(x => new { x.ShippingEventId, x.ShippingOrderId, x.BranchId })
            .HasPrincipalKey(x => new { x.Id, x.ShippingOrderId, x.BranchId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CarrierSettlementAllocation>().WithMany().HasForeignKey(x => new { x.AllocationId, x.ShippingOrderId })
            .HasPrincipalKey(x => new { x.Id, x.ShippingOrderId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CarrierEntry>().WithMany().HasForeignKey(x => new { x.ReversalOfId, x.ShippingOrderId })
            .HasPrincipalKey(x => new { x.Id, x.ShippingOrderId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CarrierSettlement> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_CarrierSettlements_Money",
                "([NetAmount] = 0 AND [MoneyTransactionId] IS NULL) OR ([NetAmount] <> 0 AND [MoneyTransactionId] IS NOT NULL)");
            table.HasCheckConstraint("CK_CarrierSettlements_Document", """
                LEN([Number]) > 0 AND [ClientSettlementKey] <> '00000000-0000-0000-0000-000000000000'
                AND ([ReversalOfId] IS NULL OR ([ReversalOfId] <> [Id] AND [Reason] IS NOT NULL AND LEN([Reason]) > 0))
                """);
        });
        builder.Property(x => x.Number).HasMaxLength(40);
        builder.Property(x => x.ExternalReference).HasMaxLength(200);
        builder.Property(x => x.Reason).HasMaxLength(500);
        builder.HasIndex(x => new { x.BranchId, x.Number }).IsUnique();
        builder.HasIndex(x => new { x.BranchId, x.ClientSettlementKey }).IsUnique();
        builder.HasIndex(x => x.MoneyTransactionId).IsUnique().HasFilter("[MoneyTransactionId] IS NOT NULL");
        builder.HasIndex(x => x.ReversalOfId).IsUnique().HasFilter("[ReversalOfId] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.CompanyId, x.PostedAtUtc, x.Id });

        builder.HasOne<CarrierBranchBalance>().WithMany().HasForeignKey(x => new { x.CompanyId, x.BranchId })
            .OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CarrierSettlement>().WithMany().HasForeignKey(x => new { x.ReversalOfId, x.BranchId, x.CompanyId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<MoneyTransaction>().WithMany().HasForeignKey(x => new { x.BranchId, x.MoneyTransactionId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.PostedById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<CarrierSettlementAllocation> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_CarrierAllocations_Amount",
            "[AppliedAmount] <> 0 AND ([OriginalAllocationId] IS NULL OR [OriginalAllocationId] <> [Id])"));
        builder.HasIndex(x => new { x.SettlementId, x.ShippingOrderId }).IsUnique();
        builder.HasIndex(x => x.OriginalAllocationId).IsUnique().HasFilter("[OriginalAllocationId] IS NOT NULL");

        builder.HasOne<CarrierSettlement>().WithMany().HasForeignKey(x => new { x.SettlementId, x.BranchId, x.CompanyId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ShippingOrder>().WithMany().HasForeignKey(x => new { x.ShippingOrderId, x.BranchId, x.CompanyId })
            .HasPrincipalKey(x => new { x.Id, x.BranchId, x.CompanyId }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<CarrierSettlementAllocation>().WithMany()
            .HasForeignKey(x => new { x.OriginalAllocationId, x.ShippingOrderId })
            .HasPrincipalKey(x => new { x.Id, x.ShippingOrderId }).OnDelete(DeleteBehavior.Restrict);
    }
}
