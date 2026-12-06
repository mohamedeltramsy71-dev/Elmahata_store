using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

/// <summary>A product with its attributes and all of its variants.</summary>
public sealed record ProductDetails(
    int Id,
    string Name,
    int? CategoryId,
    string? CategoryName,
    int? BrandId,
    string? BrandName,
    string? Description,
    bool IsSerialTracked,
    bool ReturnAllowed,
    int? ReturnDays,
    int? ExchangeDays,
    int? WarrantyDays,
    string? PolicyNotes,
    bool IsActive,
    IReadOnlyList<ProductOptionDetails> Options,
    IReadOnlyList<VariantDetails> Variants);

public sealed record ProductOptionDetails(int AttributeId, string Name, int DisplayOrder);

/// <summary>The last purchase cost is empty for a user without the permission to see costs.</summary>
public sealed record VariantDetails(
    int Id,
    int ProductId,
    string DisplayName,
    bool IsDefault,
    decimal SalePrice,
    decimal MinSalePrice,
    decimal? WebPrice,
    decimal? LastPurchaseCost,
    int ReorderLevel,
    bool IsActive,
    IReadOnlyList<VariantValueDetails> Values)
{
    internal static VariantDetails Of(
        ProductVariant variant,
        IReadOnlyList<VariantValueDetails> values,
        bool withCost) =>
        new(
            variant.Id,
            variant.ProductId,
            variant.DisplayName,
            variant.IsDefault,
            variant.SalePrice,
            variant.MinSalePrice,
            variant.WebPrice,
            withCost ? variant.LastPurchaseCost : null,
            variant.ReorderLevel,
            variant.IsActive,
            values);
}

public sealed record VariantValueDetails(int AttributeId, string AttributeName, int ValueId, string Value);

/// <summary>One row of the product list.</summary>
public sealed record ProductListItem(
    int Id,
    string Name,
    int? CategoryId,
    string? CategoryName,
    int? BrandId,
    string? BrandName,
    bool IsActive,
    bool IsSerialTracked,
    int VariantCount,
    decimal? MinPrice,
    decimal? MaxPrice);
