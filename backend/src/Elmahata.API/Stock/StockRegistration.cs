using Elmahata.Application.Stock;

namespace Elmahata.API.Stock;

internal static class StockRegistration
{
    public static IServiceCollection AddStock(this IServiceCollection services)
    {
        services.AddScoped<IStockService, StockService>();

        return services;
    }
}
