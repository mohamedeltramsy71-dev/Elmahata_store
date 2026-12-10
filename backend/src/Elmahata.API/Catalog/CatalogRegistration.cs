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
        services.AddScoped<CatalogAccess>();
        services.AddScoped<VariantNamer>();
        services.AddScoped<ProductReader>();
        services.AddScoped<ProductService>();
        services.AddScoped<ProductCodeService>();
        services.AddScoped<VariantLookupReader>();
        services.AddScoped<VariantLabelReader>();

        return services;
    }
}
