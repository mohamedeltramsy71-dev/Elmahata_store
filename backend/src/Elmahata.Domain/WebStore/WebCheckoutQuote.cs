using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public sealed class WebCheckoutQuote : IBranchOwned
{
    public Guid Id { get; set; }
    public int BranchId { get; set; }
    public long CartId { get; set; }
    public long? OrderId { get; set; }
    public byte[] CartVersion { get; set; } = [];
    public int? AccountId { get; set; }
    public long? GuestSessionId { get; set; }
    public long? SavedAddressId { get; set; }
    public long? ExtraListingVariantId { get; set; }
    public long? CouponVersionId { get; set; }
    public string Snapshot { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? AcceptedAtUtc { get; set; }
}
