using Elmahata.Application.Customers;
using Elmahata.Application.Sales;

namespace Elmahata.API.Sales;

internal static class SalesRegistration
{
    public static IServiceCollection AddSales(this IServiceCollection services)
    {
        services.AddScoped<CustomerService>();
        services.AddScoped<CashierStockReader>();
        services.AddScoped<CashierItemReader>();
        services.AddScoped<SalePreviewService>();

        return services;
    }
}
