using Elmahata.Application.Purchasing;

namespace Elmahata.API.Purchasing;

internal static class PurchasingRegistration
{
    public static IServiceCollection AddPurchasing(this IServiceCollection services)
    {
        services.AddScoped<PurchaseInvoiceReader>();
        services.AddScoped<PurchaseInvoiceService>();
        services.AddScoped<PurchaseReturnReader>();
        services.AddScoped<PurchaseReturnService>();
        services.AddScoped<SupplierPaymentReader>();
        services.AddScoped<SupplierPaymentShiftLock>();
        services.AddScoped<SupplierPaymentService>();
        services.AddScoped<SupplierReportReader>();

        return services;
    }
}
