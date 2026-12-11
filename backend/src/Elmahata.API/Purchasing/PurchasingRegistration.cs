using Elmahata.Application.Purchasing;

namespace Elmahata.API.Purchasing;

internal static class PurchasingRegistration
{
    public static IServiceCollection AddPurchasing(this IServiceCollection services)
    {
        services.AddScoped<PurchaseInvoiceReader>();
        services.AddScoped<PurchaseInvoiceService>();

        return services;
    }
}