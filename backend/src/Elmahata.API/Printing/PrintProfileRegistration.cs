using Elmahata.Application.Printing;

namespace Elmahata.API.Printing;

internal static class PrintProfileRegistration
{
    public static IServiceCollection AddPrintProfiles(this IServiceCollection services)
    {
        services.AddScoped<PrintProfileReader>();
        services.AddScoped<PrintProfileService>();
        services.AddScoped<TerminalPrinterReader>();
        services.AddScoped<TerminalPrinterService>();

        return services;
    }
}
