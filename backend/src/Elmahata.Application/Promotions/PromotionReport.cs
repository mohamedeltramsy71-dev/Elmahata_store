using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Promotions;

namespace Elmahata.Application.Promotions;

public sealed class PromotionReportQuery
{
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }
    public PromotionChannel? Channel { get; init; }
    public long? PromotionId { get; init; }
    public long? CouponId { get; init; }
    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;
    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 25;
}

public sealed record PromotionReport(DateTime FromUtc, DateTime ToUtcExclusive, int? BranchId,
    decimal IssuedDiscount, decimal ReturnedDiscount, decimal RemainingDiscount,
    decimal TrackedGoodsSold, decimal TrackedGoodsReturned, decimal TrackedGoodsNet,
    IReadOnlyList<PromotionReportGroup> Groups, IReadOnlyList<PromotionUseStatusTotal> UsageTotals,
    PagedResult<PromotionReportAllocation> Allocations, PagedResult<PromotionReportUse> Uses);

public sealed record PromotionReportGroup(int BranchId, PromotionChannel Channel, PriceDiscountSource Source,
    long? PromotionId, long? CouponId, decimal IssuedDiscount, decimal ReturnedDiscount, decimal RemainingDiscount);
public sealed record PromotionUseStatusTotal(BenefitStatus Status, int Count);
public sealed record PromotionReportAllocation(long Id, long PriceDocumentId, long PriceLineId, int LineNo, int VariantId,
    long? SaleInvoiceId, DateTime SaleAtUtc, int BranchId, PromotionChannel Channel, PriceDiscountSource Source,
    long? PromotionId, long? CouponId, long? PromotionVersionId, long? CouponVersionId, long? TierId,
    long? BenefitUseId, string Title, decimal OriginalDiscount, decimal IssuedDiscount, decimal ReturnedDiscount, decimal RemainingDiscount);
public sealed record PromotionReportUse(long Id, long PriceDocumentId, int BranchId, PromotionChannel Channel,
    long? PromotionId, long? CouponId, BenefitStatus Status, DateTime LastEventAtUtc, DateTime? ReservedUntilUtc);
