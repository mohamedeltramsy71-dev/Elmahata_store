using Elmahata.Application.Settings;

namespace Elmahata.API.Settings;

internal static class SettingsRegistration
{
    public static IServiceCollection AddAppSettings(this IServiceCollection services)
    {
        services.AddScoped<SettingsReader>();
        services.AddScoped<SettingsService>();

        return services;
    }
}
