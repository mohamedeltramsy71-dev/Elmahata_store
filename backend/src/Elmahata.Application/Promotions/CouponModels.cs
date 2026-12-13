using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Promotions;

public sealed record CouponTermsInput(DateTime StartsAtUtc, DateTime EndsAtUtc, SaleDiscountMode Mode, decimal Value,
    decimal? MaxDiscount, int? MaxUsers, CouponAudience Audience, bool AllowOnDiscountedItems = false);

public sealed record CreateCouponRequest(string Code, CouponTermsInput Terms);
public sealed record UpdateCouponRequest(int ExpectedVersionNo, CouponTermsInput Terms);
public sealed record CouponVersionRequest(int ExpectedVersionNo);
public sealed record DistributeCouponRequest(int ExpectedVersionNo, string RequestKey, CouponSelectionMode SelectionMode,
    IReadOnlyList<int>? AccountIds, int? Count);

public sealed class CouponListQuery
{
    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 25;
}

public sealed record CouponDetails(long Id, string Code, CampaignStatus Status, long VersionId, int VersionNo,
    DateTime? PublishedAtUtc, CouponTermsInput Terms);
public sealed record CouponDistributionDetails(long Id, long CouponId, long CouponVersionId, CouponSelectionMode SelectionMode,
    IReadOnlyList<int> AccountIds);
public sealed record CouponUseDetails(long Id, int AccountId, Guid? OrderKey, BenefitStatus Status, DateTime? ReservedUntilUtc);
public sealed record CouponQuote(long CouponId, long VersionId, CouponPricing Pricing);
public sealed record ReserveCouponRequest(long PriceDocumentId, int AccountId, Guid OrderKey, long ExpectedVersionId,
    DateTime ReservedUntilUtc);
public sealed record CouponHoldKey(long UseId, int AccountId, Guid OrderKey);
public sealed record CouponCorrection(string EventKey, bool Cancelled, bool HasReplacement,
    IReadOnlyDictionary<int, int>? CumulativeReturnedByLine = null);
