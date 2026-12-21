using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.WebStore;

public sealed class WebCategoryRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(150, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(120, ErrorMessage = ValidationMessages.MaxLength)]
    public string Slug { get; init; } = string.Empty;

    public long? ParentId { get; init; }
    public int SortOrder { get; init; }
}

public sealed class WebListingRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int ProductId { get; init; }

    public long CategoryId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(120, ErrorMessage = ValidationMessages.MaxLength)]
    public string Slug { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string Title { get; init; } = string.Empty;

    [MaxLength(1000, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Description { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? FeaturedRank { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<int> VariantIds { get; init; } = [];
}

public class WebCatalogPage
{
    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;

    public long? CategoryId { get; init; }
}

public sealed record WebCategoryDetails(long Id, long? ParentId, string Name, string Slug, int SortOrder, bool IsActive);
public sealed record WebListingDetails(long Id, int ProductId, long CategoryId, string Slug, string Title,
    string? Description, DateTime? PublishedAtUtc, DateTime? HiddenAtUtc, IReadOnlyList<int> VariantIds)
{
    public IReadOnlyList<WebListingVariantDetails> Variants { get; init; } = [];
    public int? FeaturedRank { get; init; }
}
public sealed record WebListingVariantDetails(long ListingVariantId, int VariantId);
public sealed record WebCatalogVariant(int Id, string Name, bool Available)
{
    public long? ListingVariantId { get; init; }
    public decimal? BasePrice { get; init; }
    public decimal? UnitPrice { get; init; }
    public IReadOnlyList<WebCatalogAttribute> Attributes { get; init; } = [];
}
public sealed record WebCatalogProduct(long Id, string Slug, string Title, string? Description, long CategoryId,
    IReadOnlyList<WebCatalogVariant> Variants)
{
    public int? BrandId { get; init; }
    public string? BrandName { get; init; }
    public decimal? FromPrice { get; init; }
    public long? CoverImageId { get; init; }
}
public sealed record WebPublicationCandidate(int ProductId, string Name, IReadOnlyList<WebCatalogVariant> Variants);
