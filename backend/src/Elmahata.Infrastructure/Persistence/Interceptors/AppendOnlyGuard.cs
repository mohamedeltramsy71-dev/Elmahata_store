using Elmahata.Domain.Activity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence.Interceptors;

/// <summary>Activity logs can only be added.</summary>
public sealed class AppendOnlyGuard : ChangeInspectionInterceptor
{
    protected override void Inspect(DbContext context)
    {
        var changed = context.ChangeTracker
            .Entries<ActivityLog>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (changed)
        {
            throw new InvalidOperationException("Activity logs cannot be changed or deleted.");
        }
    }
}
