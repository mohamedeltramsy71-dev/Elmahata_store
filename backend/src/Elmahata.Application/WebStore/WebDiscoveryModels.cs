using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.WebStore;

public enum WebCatalogSort
{
    Relevance,
    Featured,
    PriceAscending,
    PriceDescending,
    BestSelling,
}

public sealed class WebDiscoveryQuery : WebCatalogPage
{
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Q { get; init; }
    public int? BrandId { get; init; }
    public decimal? MinPrice { get; init; }
    public decimal? MaxPrice { get; init; }
    public WebCatalogSort Sort { get; init; }

    [Range(1, 365, ErrorMessage = ValidationMessages.Range)]
    public int SalesDays { get; init; } = 30;
}

public sealed class WebSuggestionQuery
{
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Q { get; init; }
    public long? ListingId { get; init; }
    public long[] ExcludeListingIds { get; init; } = [];

    [Range(1, 20, ErrorMessage = ValidationMessages.Range)]
    public int Take { get; init; } = 8;
}

public sealed record WebCatalogAttribute(string Name, string Value);
public sealed record WebCatalogProductDetail(WebCatalogProduct Product, IReadOnlyList<WebProductImageDetails> Images);
public sealed record WebSearchSuggestion(long ListingId, string Slug, string Title);
public sealed record WebCatalogSuggestions(IReadOnlyList<WebSearchSuggestion> Search,
    IReadOnlyList<WebCatalogProduct> Related);
