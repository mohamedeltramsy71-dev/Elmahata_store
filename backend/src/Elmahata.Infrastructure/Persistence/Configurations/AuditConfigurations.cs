using Elmahata.Domain.Activity;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Idempotency;
using Elmahata.Domain.Terminals;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Elmahata.Infrastructure.Persistence.Configurations;

internal sealed class AuditConfigurations :
    IEntityTypeConfiguration<ActivityLog>,
    IEntityTypeConfiguration<IdempotencyKey>
{
    public void Configure(EntityTypeBuilder<ActivityLog> builder)
    {
        builder.Property(log => log.Action).HasMaxLength(100);
        builder.Property(log => log.EntityType).HasMaxLength(100);
        builder.Property(log => log.EntityId).HasMaxLength(50);
        builder.Property(log => log.Reason).HasMaxLength(300);
        builder.Property(log => log.IpAddress).HasMaxLength(45);

        builder.HasIndex(log => new { log.EntityType, log.EntityId });
        builder.HasIndex(log => new { log.UserId, log.CreatedAtUtc });
        builder.HasIndex(log => log.CreatedAtUtc);

        builder.HasOne(log => log.User)
            .WithMany()
            .HasForeignKey(log => log.UserId)
            .OnDelete(DeleteBehavior.Restrict);

        // No navigations: a record is read by these ids and never loads what they name.
        builder.HasOne<Branch>()
            .WithMany()
            .HasForeignKey(log => log.BranchId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.HasOne<Terminal>()
            .WithMany()
            .HasForeignKey(log => log.TerminalId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    public void Configure(EntityTypeBuilder<IdempotencyKey> builder)
    {
        builder.Property(entry => entry.Key).HasMaxLength(100);
        builder.Property(entry => entry.Method).HasMaxLength(10);
        builder.Property(entry => entry.Path).HasMaxLength(300);
        builder.Property(entry => entry.RequestHash).HasMaxLength(64);

        builder.HasIndex(entry => new { entry.UserId, entry.Key }).IsUnique();

        builder.HasOne(entry => entry.User)
            .WithMany()
            .HasForeignKey(entry => entry.UserId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}
