using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public sealed class WebCategory : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long? ParentId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public int SortOrder { get; set; }
    public bool IsActive { get; set; } = true;
    public byte[] RowVersion { get; set; } = [];
}

public sealed class WebListing : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public long CategoryId { get; set; }
    public WebCategory Category { get; set; } = null!;
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? FeaturedRank { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime? HiddenAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public ICollection<WebListingVariant> Variants { get; } = [];
}

public sealed class WebListingVariant : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long ListingId { get; set; }
    public WebListing Listing { get; set; } = null!;
    public int VariantId { get; set; }
    public ProductVariant Variant { get; set; } = null!;
    public bool IsVisible { get; set; }
    public int SortOrder { get; set; }
}
