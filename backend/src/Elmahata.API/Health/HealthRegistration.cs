using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Elmahata.API.Health;

internal static class HealthRegistration
{
    private const string DatabaseCheck = "database";

    // Shorter than the connection timeout, so a monitor gets its answer in time.
    private static readonly TimeSpan DatabaseTimeout = TimeSpan.FromSeconds(5);

    public static IServiceCollection AddApiHealth(this IServiceCollection services)
    {
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>(DatabaseCheck, timeout: DatabaseTimeout);

        return services;
    }

    // Anyone may call it, so it says only whether things work. The reason of a failure is logged.
    public static IEndpointRouteBuilder MapApiHealth(this IEndpointRouteBuilder endpoints)
    {
        var readiness = new HealthCheckOptions { ResponseWriter = WriteReadinessAsync };
        endpoints.MapHealthChecks("/health", readiness).AllowAnonymous();
        endpoints.MapHealthChecks("/health/ready", readiness).WithMetadata(new HealthProbeEndpoint()).AllowAnonymous();
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false,
            ResponseWriter = WriteLivenessAsync,
        }).WithMetadata(new HealthProbeEndpoint()).AllowAnonymous();

        return endpoints;
    }

    private static Task WriteReadinessAsync(HttpContext context, HealthReport report) =>
        context.Response.WriteAsJsonAsync(
            new HealthResponse(report.Status.ToString(), report.Entries[DatabaseCheck].Status.ToString()),
            context.RequestAborted);

    private static Task WriteLivenessAsync(HttpContext context, HealthReport report) =>
        context.Response.WriteAsJsonAsync(new { Status = report.Status.ToString() }, context.RequestAborted);
}

internal sealed class HealthProbeEndpoint { }
