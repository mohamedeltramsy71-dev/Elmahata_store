using Elmahata.Application.Suppliers;

namespace Elmahata.API.Suppliers;

internal static class SupplierRegistration
{
    public static IServiceCollection AddSuppliers(this IServiceCollection services)
    {
        services.AddScoped<SupplierReader>();
        services.AddScoped<SupplierService>();
        services.AddScoped<SupplierLedgerWriter>();
        services.AddScoped<SupplierAccountReader>();
        services.AddScoped<SupplierAccountService>();

        return services;
    }
}