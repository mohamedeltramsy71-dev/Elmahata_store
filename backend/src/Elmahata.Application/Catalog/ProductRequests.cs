using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Catalog;

/// <summary>The details written for a product, new or existing.</summary>
public abstract class ProductDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    public int? CategoryId { get; init; }

    public int? BrandId { get; init; }

    [MaxLength(1000, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Description { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsSerialTracked { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? ReturnAllowed { get; init; }

    [Range(0, 3650, ErrorMessage = ValidationMessages.Range)]
    public int? ReturnDays { get; init; }

    [Range(0, 3650, ErrorMessage = ValidationMessages.Range)]
    public int? ExchangeDays { get; init; }

    [Range(0, 3650, ErrorMessage = ValidationMessages.Range)]
    public int? WarrantyDays { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? PolicyNotes { get; init; }
}

/// <summary>The details written for a variant, new or existing.</summary>
public abstract class VariantDetailsRequest
{
    /// <summary>One value for each attribute of the product, in any order.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<int> ValueIds { get; init; } = [];

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? SalePrice { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? MinSalePrice { get; init; }

    /// <summary>Blank means the shop price.</summary>
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? WebPrice { get; init; }

    [Range(0, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int ReorderLevel { get; init; }
}

public sealed class CreateVariantRequest : VariantDetailsRequest
{
}

public sealed class UpdateVariantRequest : VariantDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }
}

/// <summary>A new product comes with its first variant, which is the default one.</summary>
public sealed class CreateProductRequest : ProductDetailsRequest
{
    /// <summary>The attributes its variants differ by, in the order they are written in names.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<int> AttributeIds { get; init; } = [];

    [Required(ErrorMessage = ValidationMessages.Required)]
    public CreateVariantRequest Variant { get; init; } = new();
}

public sealed class UpdateProductRequest : ProductDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public bool? IsActive { get; init; }
}

/// <summary>New attributes for a product that still has one variant, with the values of that variant.</summary>
public sealed class UpdateProductOptionsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<int> AttributeIds { get; init; } = [];

    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<int> ValueIds { get; init; } = [];
}

/// <summary>Which products to list.</summary>
public sealed class ProductListQuery
{
    public const int DefaultPageSize = 20;
    public const int MaxPageSize = 100;

    /// <summary>Words of the name or of the values. Every word must match.</summary>
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    /// <summary>A category and everything under it.</summary>
    public int? CategoryId { get; init; }

    public int? BrandId { get; init; }

    /// <summary>Products with a variant priced from this amount.</summary>
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? MinPrice { get; init; }

    /// <summary>Products with a variant priced up to this amount.</summary>
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? MaxPrice { get; init; }

    public bool? IsActive { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, MaxPageSize, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = DefaultPageSize;
}
