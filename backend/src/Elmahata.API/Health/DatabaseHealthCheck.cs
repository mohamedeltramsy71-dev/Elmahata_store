using Elmahata.Application.Abstractions;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Elmahata.API.Health;

internal sealed class DatabaseHealthCheck : IHealthCheck
{
    private readonly IDatabasePing _database;

    public DatabaseHealthCheck(IDatabasePing database)
    {
        _database = database;
    }

    // A failure is thrown on, so the framework logs it and reports the check as unhealthy.
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        await _database.PingAsync(cancellationToken);

        return HealthCheckResult.Healthy();
    }
}
