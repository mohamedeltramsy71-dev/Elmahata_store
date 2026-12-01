using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;

namespace Elmahata.API.Activity;

internal static class ActivityRegistration
{
    public static IServiceCollection AddActivityLog(this IServiceCollection services)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton<IRequestOrigin, HttpRequestOrigin>();
        services.AddScoped<IActivityLogger, ActivityLogger>();
        services.AddScoped<ActivityLogService>();

        return services;
    }
}
