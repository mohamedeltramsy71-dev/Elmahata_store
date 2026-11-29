using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Elmahata.Infrastructure.Persistence.Interceptors;

/// <summary>Inspects tracked changes before both synchronous and asynchronous saves.</summary>
public abstract class ChangeInspectionInterceptor : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(
        DbContextEventData eventData,
        InterceptionResult<int> result)
    {
        InspectContext(eventData);

        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData,
        InterceptionResult<int> result,
        CancellationToken cancellationToken = default)
    {
        InspectContext(eventData);

        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    protected abstract void Inspect(DbContext context);

    private void InspectContext(DbContextEventData eventData)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        if (eventData.Context is not null)
        {
            Inspect(eventData.Context);
        }
    }
}
