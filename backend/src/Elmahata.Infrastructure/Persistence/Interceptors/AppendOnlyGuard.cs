using Elmahata.Domain.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence.Interceptors;

/// <summary>Entities marked as append only can only be added.</summary>
public sealed class AppendOnlyGuard : ChangeInspectionInterceptor
{
    protected override void Inspect(DbContext context)
    {
        var changed = context.ChangeTracker
            .Entries<IAppendOnly>()
            .FirstOrDefault(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (changed is not null)
        {
            throw new InvalidOperationException(
                $"{changed.Metadata.ClrType.Name} is append only and cannot be changed or deleted.");
        }
    }
}
