using Elmahata.Application.Shifts;
using Elmahata.Application.Terminals;

namespace Elmahata.API.Shifts;

internal static class ShiftRegistration
{
    public static IServiceCollection AddShiftManagement(this IServiceCollection services)
    {
        services.AddScoped<TerminalReader>();
        services.AddScoped<TerminalService>();
        services.AddScoped<IShiftCashCalculator, OpeningShiftCashCalculator>();
        services.AddScoped<ShiftReader>();
        services.AddScoped<ShiftService>();

        return services;
    }
}
