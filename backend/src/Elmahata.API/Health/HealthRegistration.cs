using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Elmahata.API.Health;

internal static class HealthRegistration
{
    private const string HealthPath = "/health";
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
        endpoints.MapHealthChecks(HealthPath, new HealthCheckOptions { ResponseWriter = WriteAsync })
            .AllowAnonymous();

        return endpoints;
    }

    private static Task WriteAsync(HttpContext context, HealthReport report) =>
        context.Response.WriteAsJsonAsync(
            new HealthResponse(report.Status.ToString(), report.Entries[DatabaseCheck].Status.ToString()),
            context.RequestAborted);
}
