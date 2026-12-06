using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

/// <summary>What the activity log keeps about a product.</summary>
internal sealed record ProductSnapshot(
    string Name,
    int? CategoryId,
    int? BrandId,
    string? Description,
    bool IsSerialTracked,
    bool ReturnAllowed,
    int? ReturnDays,
    int? ExchangeDays,
    int? WarrantyDays,
    string? PolicyNotes,
    bool IsActive)
{
    public static ProductSnapshot Of(Product product) =>
        new(
            product.Name,
            product.CategoryId,
            product.BrandId,
            product.Description,
            product.IsSerialTracked,
            product.ReturnAllowed,
            product.ReturnDays,
            product.ExchangeDays,
            product.WarrantyDays,
            product.PolicyNotes,
            product.IsActive);
}

/// <summary>What the activity log keeps about the attributes of a product.</summary>
internal sealed record ProductOptionsSnapshot(string AttributeIds, string AttributesKey);

/// <summary>What the activity log keeps about a variant. The cost is not part of it.</summary>
internal sealed record VariantSnapshot(
    int ProductId,
    string DisplayName,
    string AttributesKey,
    bool IsDefault,
    decimal SalePrice,
    decimal MinSalePrice,
    decimal? WebPrice,
    int ReorderLevel,
    bool IsActive)
{
    public static VariantSnapshot Of(ProductVariant variant) =>
        new(
            variant.ProductId,
            variant.DisplayName,
            variant.AttributesKey,
            variant.IsDefault,
            variant.SalePrice,
            variant.MinSalePrice,
            variant.WebPrice,
            variant.ReorderLevel,
            variant.IsActive);
}
