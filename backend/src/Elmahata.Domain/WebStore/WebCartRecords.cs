using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public enum WebCartStatus : byte
{
    Active = 1,
    Merged = 2,
}

public sealed class WebCart : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int? AccountId { get; set; }
    public long? GuestSessionId { get; set; }
    public WebCartStatus Status { get; set; } = WebCartStatus.Active;
    public long? MergedIntoCartId { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
    public ICollection<WebCartItem> Items { get; } = [];
}

public sealed class WebCartItem : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long CartId { get; set; }
    public WebCart Cart { get; set; } = null!;
    public long ListingVariantId { get; set; }
    public int Quantity { get; set; }
    public bool IsExtra { get; set; }
}

public sealed class WebFavorite : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public int AccountId { get; set; }
    public long ListingId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
}
