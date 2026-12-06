using Elmahata.Application.Catalog;

namespace Elmahata.API.Catalog;

internal static class CatalogRegistration
{
    public static IServiceCollection AddCatalog(this IServiceCollection services)
    {
        services.AddScoped<CategoryReader>();
        services.AddScoped<CategoryService>();
        services.AddScoped<BrandReader>();
        services.AddScoped<BrandService>();
        services.AddScoped<VariantAttributeReader>();
        services.AddScoped<VariantAttributeService>();

        return services;
    }
}
