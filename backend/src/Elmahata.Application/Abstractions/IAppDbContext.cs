using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Elmahata.Application.Abstractions;

/// <summary>
/// The database as seen by application services.
/// Entity sets are added together with the entities.
/// </summary>
public interface IAppDbContext
{
    /// <summary>Gives access to transactions.</summary>
    DatabaseFacade Database { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
