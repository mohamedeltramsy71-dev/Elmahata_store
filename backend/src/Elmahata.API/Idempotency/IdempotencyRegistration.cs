using Elmahata.Application.Idempotency;

namespace Elmahata.API.Idempotency;

internal static class IdempotencyRegistration
{
    public static IServiceCollection AddIdempotency(this IServiceCollection services)
    {
        services.AddScoped<IdempotencyService>();
        services.AddHostedService<IdempotencyCleanupService>();

        return services;
    }
}
