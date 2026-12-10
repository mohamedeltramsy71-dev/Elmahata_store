using Elmahata.Application.Imports;
using Elmahata.Application.Stock;

namespace Elmahata.API.Stock;

internal static class StockRegistration
{
    public static IServiceCollection AddStock(this IServiceCollection services)
    {
        services.AddScoped<IStockService, StockService>();
        services.AddScoped<IProductUnitService, ProductUnitService>();
        services.AddScoped<ProductUnitReader>();
        services.AddScoped<ProductUnitOperationService>();
        services.AddScoped<StockBranchResolver>();
        services.AddScoped<StockReader>();
        services.AddScoped<StockOperationService>();
        services.AddScoped<StockCountReader>();
        services.AddScoped<StockCountService>();
        services.AddScoped<StockCountEntryService>();
        services.AddScoped<StockCountPostingService>();
        services.AddScoped<ProductImportPreviewService>();
        services.AddScoped<ImportReader>();
        services.AddScoped<ProductImportApplyService>();

        return services;
    }
}
