using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public enum WebMediaPurpose : byte
{
    Catalog = 1,
    PaymentProof = 2,
}

public sealed class WebMedia : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public WebMediaPurpose Purpose { get; set; }
    public Guid ObjectKey { get; set; }
    public string ContentType { get; set; } = string.Empty;
    public int SizeBytes { get; set; }
    public DateTime UploadedAtUtc { get; set; }
    public int? OwnerAccountId { get; set; }
    public long? OwnerSessionId { get; set; }
}

public sealed class WebCatalogImageContent
{
    public long MediaId { get; set; }
    public WebMedia Media { get; set; } = null!;
    public byte[] Bytes { get; set; } = [];
    public ICollection<WebCatalogImageVariant> Variants { get; set; } = [];
}

public sealed class WebCatalogImageVariant
{
    public long MediaId { get; set; }
    public WebCatalogImageContent Original { get; set; } = null!;
    public int Width { get; set; }
    public int Height { get; set; }
    public Guid ObjectKey { get; set; }
    public byte[] Bytes { get; set; } = [];
}

public sealed class WebPaymentProofContent
{
    public long MediaId { get; set; }
    public WebMedia Media { get; set; } = null!;
    public byte[] Bytes { get; set; } = [];
}

public sealed class WebProductImage : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long ListingId { get; set; }
    public long? ListingVariantId { get; set; }
    public long MediaId { get; set; }
    public string? AltText { get; set; }
    public int SortOrder { get; set; }
    public bool IsCover { get; set; }
}
