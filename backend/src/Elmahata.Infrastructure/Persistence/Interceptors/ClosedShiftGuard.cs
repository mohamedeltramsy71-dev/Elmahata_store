using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence.Interceptors;

/// <summary>Shifts are never deleted, and a closed shift is never changed.</summary>
public sealed class ClosedShiftGuard : ChangeInspectionInterceptor
{
    protected override void Inspect(DbContext context)
    {
        foreach (var entry in context.ChangeTracker.Entries<Shift>())
        {
            if (entry.State == EntityState.Deleted)
            {
                throw new InvalidOperationException("Shifts cannot be deleted.");
            }

            // The original status allows the save that closes an open shift.
            if (entry.State == EntityState.Modified
                && entry.Property(shift => shift.Status).OriginalValue == ShiftStatus.Closed)
            {
                throw new InvalidOperationException("A closed shift cannot be changed.");
            }
        }
    }
}
