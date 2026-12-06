using Elmahata.Domain.Catalog;

namespace Elmahata.Application.Catalog;

public sealed record ProductCodeDetails(
    int Id,
    int VariantId,
    string Code,
    ProductCodeType CodeType,
    bool IsPrimary,
    bool IsActive)
{
    internal static ProductCodeDetails Of(ProductCode code) =>
        new(code.Id, code.VariantId, code.Code, code.CodeType, code.IsPrimary, code.IsActive);
}

/// <summary>A variant as the cashier finds it. The cost is empty for a user without the permission to see costs.</summary>
public sealed record VariantSearchItem(
    int VariantId,
    int ProductId,
    string ProductName,
    string DisplayName,
    bool IsSerialTracked,
    decimal SalePrice,
    decimal MinSalePrice,
    decimal? WebPrice,
    decimal? LastPurchaseCost,
    string? PrimaryCode);

/// <summary>What the activity log keeps about a code.</summary>
internal sealed record ProductCodeSnapshot(
    int VariantId,
    string Code,
    ProductCodeType CodeType,
    bool IsPrimary,
    bool IsActive)
{
    public static ProductCodeSnapshot Of(ProductCode code) =>
        new(code.VariantId, code.Code, code.CodeType, code.IsPrimary, code.IsActive);
}
