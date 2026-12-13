using Elmahata.Domain.Common;
using Elmahata.Domain.Sales;

namespace Elmahata.Domain.Promotions;

public enum CouponAudience : byte { AllAccounts = 1, Assigned = 2 }

public enum CouponSelectionMode : byte { Explicit = 1, Random = 2 }

public sealed class Coupon
{
    public long Id { get; set; }
    public string NormalizedCode { get; set; } = string.Empty;
    public CampaignStatus Status { get; set; } = CampaignStatus.Draft;
    public byte[] RowVersion { get; set; } = [];
}

public sealed class CouponVersion
{
    public long Id { get; set; }
    public long CouponId { get; set; }
    public int VersionNo { get; set; }
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedById { get; set; }
    public SaleDiscountMode Mode { get; set; }
    public decimal Value { get; set; }
    public decimal? MaxDiscount { get; set; }
    public int? MaxUsers { get; set; }
    public bool AllowOnDiscountedItems { get; set; }
    public CouponAudience Audience { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime? SupersededAtUtc { get; set; }
}

public sealed class CouponDistribution : IAppendOnly
{
    public long Id { get; set; }
    public long CouponId { get; set; }
    public long CouponVersionId { get; set; }
    public CouponSelectionMode SelectionMode { get; set; }
    public int RequestedCount { get; set; }
    public int CreatedById { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public string RequestKey { get; set; } = string.Empty;
}

public sealed class CouponRecipient : IAppendOnly
{
    public long CouponId { get; set; }
    public int AccountId { get; set; }
    public long DistributionId { get; set; }
    public DateTime AssignedAtUtc { get; set; }
}
