using Elmahata.Domain.Common;

namespace Elmahata.Domain.WebStore;

public enum WebGrantPurpose : byte { Tracking = 1, Review = 2, VerifiedPhone = 3 }

public sealed class WebGuestGrant : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public WebGrantPurpose Purpose { get; set; }
    public string TokenHash { get; set; } = string.Empty;
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? RevokedAtUtc { get; set; }
}

public sealed class WebPhoneChallenge : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public string ProtectedCode { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; }
    public DateTime ExpiresAtUtc { get; set; }
    public DateTime? ClosedAtUtc { get; set; }
    public int Attempts { get; set; }
}

public sealed class WebReview : IBranchOwned
{
    public long Id { get; set; }
    public int BranchId { get; set; }
    public long OrderId { get; set; }
    public int? ProductId { get; set; }
    public int Stars { get; set; }
    public int? ServiceStars { get; set; }
    public int? DeliveryStars { get; set; }
    public string? Comment { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? HiddenAtUtc { get; set; }
    public int? HiddenById { get; set; }
    public string? Reason { get; set; }
}
