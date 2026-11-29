namespace Elmahata.API.Versioning;

internal static class VersioningRegistration
{
    /// <summary>A wrong minimum version stops the application from starting.</summary>
    public static IServiceCollection AddClientVersioning(this IServiceCollection services)
    {
        services.AddOptions<ClientVersionSettings>()
            .BindConfiguration(ClientVersionSettings.SectionName)
            .Validate(
                settings => ClientVersion.TryParse(settings.MinClientVersion, out _),
                "Api:MinClientVersion must be three numbers, such as 1.0.0.")
            .ValidateOnStart();

        return services;
    }

    public static IApplicationBuilder UseClientVersionGate(this IApplicationBuilder app) =>
        app.UseMiddleware<ClientVersionGate>();
}
