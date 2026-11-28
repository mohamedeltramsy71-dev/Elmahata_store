using Elmahata.Application.Abstractions;
using Elmahata.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace Elmahata.Infrastructure.Persistence.Interceptors;

/// <summary>Fills the tracking columns and the branch of changed entities.</summary>
public sealed class AuditInterceptor : ChangeInspectionInterceptor
{
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public AuditInterceptor(IClock clock, ICurrentUser currentUser)
    {
        _clock = clock;
        _currentUser = currentUser;
    }

    protected override void Inspect(DbContext context)
    {
        var now = _clock.UtcNow;

        foreach (var entry in context.ChangeTracker.Entries<AuditableEntity>())
        {
            Stamp(entry, now);
        }

        foreach (var entry in context.ChangeTracker.Entries<IBranchOwned>())
        {
            ApplyBranch(entry);
        }
    }

    private static void KeepOriginal(PropertyEntry property)
    {
        property.CurrentValue = property.OriginalValue;
        property.IsModified = false;
    }

    private void Stamp(EntityEntry<AuditableEntity> entry, DateTime now)
    {
        if (entry.State == EntityState.Added)
        {
            entry.Property(entity => entity.CreatedAtUtc).CurrentValue = now;
            entry.Property(entity => entity.CreatedById).CurrentValue = _currentUser.UserId;
            entry.Property(entity => entity.UpdatedAtUtc).CurrentValue = null;
            entry.Property(entity => entity.UpdatedById).CurrentValue = null;
        }
        else if (entry.State == EntityState.Modified)
        {
            KeepOriginal(entry.Property(entity => entity.CreatedAtUtc));
            KeepOriginal(entry.Property(entity => entity.CreatedById));
            entry.Property(entity => entity.UpdatedAtUtc).CurrentValue = now;
            entry.Property(entity => entity.UpdatedById).CurrentValue = _currentUser.UserId;
        }
    }

    private void ApplyBranch(EntityEntry<IBranchOwned> entry)
    {
        if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
        {
            return;
        }

        var branch = entry.Property(nameof(IBranchOwned.BranchId));

        if (entry.State == EntityState.Added
            && (int)branch.CurrentValue! == 0
            && _currentUser.BranchId is int currentBranchId)
        {
            branch.CurrentValue = currentBranchId;
        }

        var branchId = (int)branch.CurrentValue!;

        if (branchId == 0)
        {
            throw new InvalidOperationException("Branch owned data must have a branch.");
        }

        EnsureCanWrite(branchId);

        if (entry.State != EntityState.Added)
        {
            EnsureCanWrite((int)branch.OriginalValue!);
        }
    }

    // Anonymous and system operations (such as seeding) state the branch explicitly.
    private void EnsureCanWrite(int branchId)
    {
        if (_currentUser.IsAuthenticated
            && !_currentUser.HasAllBranchAccess
            && _currentUser.BranchId != branchId)
        {
            throw new InvalidOperationException("The user cannot change another branch's data.");
        }
    }
}
