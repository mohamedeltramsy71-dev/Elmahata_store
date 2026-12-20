using Elmahata.Domain.ServiceProviders;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Infrastructure.Persistence.Interceptors;

/// <summary>Protects the service directory's original identity and registration data.</summary>
public sealed class ServiceDirectoryGuard : ChangeInspectionInterceptor
{
    protected override void Inspect(DbContext context)
    {
        if (context.ChangeTracker.Entries().Any(entry =>
                entry.Entity is ServiceCompany or ServiceMachine && entry.State == EntityState.Deleted))
        {
            throw new InvalidOperationException("Service companies and machines must be retired instead of deleted.");
        }

        foreach (var entry in context.ChangeTracker.Entries<ServiceCompany>().Where(entry => entry.State == EntityState.Modified))
        {
            if (entry.Property(x => x.CreatedAtUtc).IsModified || entry.Property(x => x.CreatedById).IsModified)
            {
                throw new InvalidOperationException("Service company registration details are immutable.");
            }
        }

        foreach (var entry in context.ChangeTracker.Entries<ServiceMachine>().Where(entry => entry.State == EntityState.Modified))
        {
            if (entry.Property(x => x.ProviderId).IsModified || entry.Property(x => x.Code).IsModified
                || entry.Property(x => x.NormalizedCode).IsModified || entry.Property(x => x.StartDate).IsModified
                || entry.Property(x => x.CreatedAtUtc).IsModified || entry.Property(x => x.CreatedById).IsModified)
            {
                throw new InvalidOperationException("Service machine identity and registration details are immutable.");
            }

            if (entry.Property(x => x.InitialBalance).IsModified)
            {
                var machine = entry.Entity;
                if (context.Database.CurrentTransaction is null
                    || context.ChangeTracker.Entries<ServiceOperation>().Any(operation =>
                        operation.State == EntityState.Added && operation.Entity.BranchId == machine.BranchId
                        && operation.Entity.MachineId == machine.Id)
                    || context.Set<ServiceOperation>().IgnoreQueryFilters().Any(operation =>
                        operation.BranchId == machine.BranchId && operation.MachineId == machine.Id))
                {
                    throw new InvalidOperationException("Initial balance correction requires a transaction and no recorded operations.");
                }
            }
        }
    }
}
