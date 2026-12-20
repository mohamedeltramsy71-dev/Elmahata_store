using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Domain.ServiceProviders;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class ServiceProviderConfigurations :
    IEntityTypeConfiguration<ServiceCompany>,
    IEntityTypeConfiguration<ServiceMachine>,
    IEntityTypeConfiguration<ServiceOperation>,
    IEntityTypeConfiguration<ServiceTopUp>,
    IEntityTypeConfiguration<ServiceDayClosureRevision>
{
    public void Configure(EntityTypeBuilder<ServiceCompany> builder)
    {
        builder.ToTable("ServiceProviders", table =>
        {
            table.HasCheckConstraint("CK_ServiceProviders_Name", "LEN(TRIM([Name])) > 0 AND LEN(TRIM([NormalizedName])) > 0");
            table.HasCheckConstraint("CK_ServiceProviders_Disable", """
                ([DisabledAtUtc] IS NULL AND [DisabledById] IS NULL AND [DisableReason] IS NULL)
                OR ([DisabledAtUtc] IS NOT NULL AND [DisabledById] IS NOT NULL
                    AND [DisableReason] IS NOT NULL AND LEN(TRIM([DisableReason])) > 0)
                """);
        });
        builder.Property(x => x.Name).HasMaxLength(160);
        builder.Property(x => x.NormalizedName).HasMaxLength(160);
        builder.Property(x => x.DisableReason).HasMaxLength(300);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.BranchId, x.NormalizedName }).IsUnique();
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.DisabledById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ServiceMachine> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ServiceMachines_Identity", """
                LEN(TRIM([Code])) > 0 AND LEN(TRIM([NormalizedCode])) > 0 AND LEN(TRIM([DisplayName])) > 0
                """);
            table.HasCheckConstraint("CK_ServiceMachines_InitialBalance", "[InitialBalance] >= 0");
            table.HasCheckConstraint("CK_ServiceMachines_Retirement", """
                ([RetiredOn] IS NULL AND [RetiredAtUtc] IS NULL AND [RetiredById] IS NULL AND [RetireReason] IS NULL)
                OR ([RetiredOn] IS NOT NULL AND [RetiredOn] >= [StartDate] AND [RetiredAtUtc] IS NOT NULL
                    AND [RetiredById] IS NOT NULL AND [RetireReason] IS NOT NULL AND LEN(TRIM([RetireReason])) > 0)
                """);
        });
        builder.Property(x => x.Code).HasMaxLength(64);
        builder.Property(x => x.NormalizedCode).HasMaxLength(64);
        builder.Property(x => x.DisplayName).HasMaxLength(160);
        builder.Property(x => x.RetireReason).HasMaxLength(300);
        builder.Property(x => x.RowVersion).IsRowVersion();
        builder.HasIndex(x => new { x.BranchId, x.NormalizedCode }).IsUnique();
        builder.HasIndex(x => new { x.BranchId, x.ProviderId, x.RetiredOn, x.Id });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceCompany>().WithMany().HasForeignKey(x => new { x.BranchId, x.ProviderId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.CreatedById).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.RetiredById).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ServiceOperation> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_ServiceOperations_Request", """
            [OperationId] <> '00000000-0000-0000-0000-000000000000'
            AND ([Kind] IN (1, 3) OR ([Kind] IN (2, 4) AND [Reason] IS NOT NULL AND LEN(TRIM([Reason])) > 0))
            """));
        builder.Property(x => x.Reason).HasMaxLength(300);
        builder.Property(x => x.Reference).HasMaxLength(100);
        builder.Property(x => x.ProviderNameSnapshot).HasMaxLength(160);
        builder.Property(x => x.MachineNameSnapshot).HasMaxLength(160);
        builder.HasIndex(x => new { x.BranchId, x.OperationId }).IsUnique();
        builder.HasIndex(x => new { x.BranchId, x.MachineId, x.BusinessDate, x.Id });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceMachine>().WithMany().HasForeignKey(x => new { x.BranchId, x.MachineId })
            .HasPrincipalKey(x => new { x.BranchId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<User>().WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ServiceTopUp> builder)
    {
        builder.ToTable(table => table.HasCheckConstraint("CK_ServiceTopUps_Amount", """
            [LineNo] >= 1 AND (([SignedAmount] > 0 AND [ReversalOfId] IS NULL)
            OR ([SignedAmount] < 0 AND [ReversalOfId] IS NOT NULL AND [ReversalOfId] <> [Id]))
            """));
        builder.HasIndex(x => new { x.OperationRowId, x.LineNo }).IsUnique();
        builder.HasIndex(x => x.ReversalOfId).IsUnique().HasFilter("[ReversalOfId] IS NOT NULL");
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceOperation>().WithMany()
            .HasForeignKey(x => new { x.BranchId, x.MachineId, x.OperationRowId })
            .HasPrincipalKey(x => new { x.BranchId, x.MachineId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceTopUp>().WithMany()
            .HasForeignKey(x => new { x.BranchId, x.MachineId, x.BusinessDate, x.ReversalOfId })
            .HasPrincipalKey(x => new { x.BranchId, x.MachineId, x.BusinessDate, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<ServiceDayClosureRevision> builder)
    {
        builder.ToTable(table =>
        {
            table.HasCheckConstraint("CK_ServiceDayClosures_Balances", """
                [OpeningBalance] >= 0 AND [NetTopUps] >= 0 AND [ClosingBalance] >= 0
                AND [ClosingBalance] <= [OpeningBalance] + [NetTopUps]
                """);
            table.HasCheckConstraint("CK_ServiceDayClosures_Revision", """
                ([Revision] = 1 AND [SupersedesId] IS NULL)
                OR ([Revision] > 1 AND [SupersedesId] IS NOT NULL AND [SupersedesId] <> [Id])
                """);
        });
        builder.Property(x => x.ConsumedAmount)
            .HasComputedColumnSql("CONVERT(decimal(18,2), [OpeningBalance] + [NetTopUps] - [ClosingBalance])", stored: true);
        builder.HasIndex(x => new { x.BranchId, x.MachineId, x.BusinessDate, x.Revision }).IsUnique();
        builder.HasIndex(x => new { x.OperationRowId, x.BusinessDate }).IsUnique();
        builder.HasIndex(x => x.SupersedesId).IsUnique().HasFilter("[SupersedesId] IS NOT NULL");
        builder.HasIndex(x => new { x.BranchId, x.BusinessDate, x.MachineId, x.Revision });
        builder.HasOne<Branch>().WithMany().HasForeignKey(x => x.BranchId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceOperation>().WithMany()
            .HasForeignKey(x => new { x.BranchId, x.MachineId, x.OperationRowId })
            .HasPrincipalKey(x => new { x.BranchId, x.MachineId, x.Id }).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<ServiceDayClosureRevision>().WithMany()
            .HasForeignKey(x => new { x.BranchId, x.MachineId, x.BusinessDate, x.SupersedesId })
            .HasPrincipalKey(x => new { x.BranchId, x.MachineId, x.BusinessDate, x.Id }).OnDelete(DeleteBehavior.Restrict);
    }
}
