using Elmahata.Application.Abstractions;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Elmahata.Infrastructure.Persistence.Interceptors;

/// <summary>
/// Turns removals of soft deletable entities into updates, and fills the tracking columns
/// and the branch of changed entities.
/// </summary>
public sealed class AuditInterceptor : ChangeInspectionInterceptor
{
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    private readonly WebBranchScope? _webScope;

    public AuditInterceptor(IClock clock, ICurrentUser currentUser, WebBranchScope? webScope = null)
    {
        _clock = clock;
        _currentUser = currentUser;
        _webScope = webScope;
    }

    protected override void Inspect(DbContext context)
    {
        var now = _clock.UtcNow;

        // Must run first, so that a soft deleted entity is stamped as an update.
        SoftDelete(context, now);

        foreach (var entry in context.ChangeTracker.Entries<AuditableEntity>())
        {
            Stamp(entry, now);
        }

        foreach (var entry in context.ChangeTracker.Entries<IBranchOwned>())
        {
            ApplyBranch(entry);
        }
    }

    private static void SoftDelete(DbContext context, DateTime now)
    {
        var removed = context.ChangeTracker
            .Entries<ISoftDelete>()
            .Where(entry => entry.State == EntityState.Deleted)
            .ToList();

        // Everything is checked before anything is changed.
        foreach (var entry in removed)
        {
            EnsureDependentsAreUntouched(context, entry);
        }

        foreach (var entry in removed)
        {
            // Other pending changes are dropped, as they would be by a physical delete.
            entry.CurrentValues.SetValues(entry.OriginalValues);
            entry.State = EntityState.Unchanged;
            entry.Property(entity => entity.IsDeleted).CurrentValue = true;
            entry.Property(entity => entity.DeletedAtUtc).CurrentValue = now;
        }
    }

    // EF Core cascades to loaded dependents as soon as Remove is called. The row stays now,
    // so its dependents must not be deleted or detached behind the caller's back.
    private static void EnsureDependentsAreUntouched(DbContext context, EntityEntry principal)
    {
        var tracked = context.ChangeTracker.Entries().ToList();

        foreach (var foreignKey in principal.Metadata.GetReferencingForeignKeys())
        {
            var affected = tracked.Any(dependent =>
                foreignKey.DeclaringEntityType.IsAssignableFrom(dependent.Metadata)
                && IsAffected(dependent, foreignKey, principal));

            if (affected)
            {
                throw new InvalidOperationException(
                    $"{principal.Metadata.ClrType.Name} cannot be soft deleted while a loaded "
                    + $"{foreignKey.DeclaringEntityType.ClrType.Name} would be deleted or detached. "
                    + "Handle the dependents explicitly.");
            }
        }
    }

    private static bool IsAffected(EntityEntry dependent, IForeignKey foreignKey, EntityEntry principal)
    {
        var columns = foreignKey.Properties
            .Zip(foreignKey.PrincipalKey.Properties, (property, key) => (
                Dependent: dependent.Property(property.Name),
                Key: principal.Property(key.Name).OriginalValue))
            .ToList();

        if (!columns.All(column => Equals(column.Dependent.OriginalValue, column.Key)))
        {
            return false;
        }

        if (dependent.State == EntityState.Deleted)
        {
            // Without a cascade, only the caller can have removed it.
            return foreignKey.DeleteBehavior is DeleteBehavior.Cascade or DeleteBehavior.ClientCascade;
        }

        // Emptied by EF Core. A dependent that the caller moved to another row is fine.
        return columns.Any(column => column.Dependent.IsModified
            && (column.Dependent.CurrentValue is null
                || Equals(column.Dependent.CurrentValue, column.Key)));
    }

    private static void KeepOriginal(PropertyEntry property)
    {
        property.CurrentValue = property.OriginalValue;
        property.IsModified = false;
    }

    private static bool BelongsToNewBranch(EntityEntry entry) =>
        entry.References.Any(reference =>
            reference.TargetEntry is { Entity: Branch, State: EntityState.Added });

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

        // A branch that is being created together with its data has no id and no staff yet,
        // so whoever may create it also writes that data.
        if (_webScope?.BranchId is null && entry.State == EntityState.Added && BelongsToNewBranch(entry))
        {
            return;
        }

        var branch = entry.Property(nameof(IBranchOwned.BranchId));

        if (entry.State == EntityState.Added
            && (int)branch.CurrentValue! == 0
            && (_webScope?.BranchId ?? _currentUser.BranchId) is int currentBranchId)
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
        if (_webScope?.BranchId is int webBranch && webBranch != branchId)
        {
            throw new InvalidOperationException("The store cannot change another branch's data.");
        }

        if (_currentUser.IsAuthenticated
            && !_currentUser.HasAllBranchAccess
            && _currentUser.BranchId != branchId)
        {
            throw new InvalidOperationException("The user cannot change another branch's data.");
        }
    }
}
