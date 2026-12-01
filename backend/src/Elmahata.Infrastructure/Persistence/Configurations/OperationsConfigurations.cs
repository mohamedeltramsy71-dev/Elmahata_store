using Elmahata.Domain.Branches;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class OperationsConfigurations :
    IEntityTypeConfiguration<Terminal>,
    IEntityTypeConfiguration<Shift>
{
    private const string OpenShiftFilter = "[Status] = 1";

    public void Configure(EntityTypeBuilder<Terminal> builder)
    {
        builder.Property(terminal => terminal.Name).HasMaxLength(100);
        builder.Property(terminal => terminal.MachineKey).HasMaxLength(100);

        builder.HasIndex(terminal => terminal.MachineKey).IsUnique();

        builder.HasOne(terminal => terminal.Branch)
            .WithMany()
            .HasForeignKey(terminal => terminal.BranchId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<Shift> builder)
    {
        builder.Property(shift => shift.Notes).HasMaxLength(500);
        builder.Property(shift => shift.RowVersion).IsRowVersion();

        // One open shift per cashier and one per terminal.
        builder.HasIndex(shift => shift.CashierId).IsUnique().HasFilter(OpenShiftFilter);
        builder.HasIndex(shift => shift.TerminalId).IsUnique().HasFilter(OpenShiftFilter);

        // Lists are ordered by opening time, alone or within a branch, cashier or terminal.
        builder.HasIndex(shift => shift.OpenedAtUtc);
        builder.HasIndex(shift => new { shift.BranchId, shift.OpenedAtUtc });
        builder.HasIndex(shift => new { shift.CashierId, shift.OpenedAtUtc });
        builder.HasIndex(shift => new { shift.TerminalId, shift.OpenedAtUtc });

        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(shift => shift.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(shift => shift.Terminal)
            .WithMany()
            .HasForeignKey(shift => shift.TerminalId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(shift => shift.Cashier)
            .WithMany()
            .HasForeignKey(shift => shift.CashierId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne(shift => shift.ClosedBy)
            .WithMany()
            .HasForeignKey(shift => shift.ClosedById)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
