using Elmahata.Domain.Common;

namespace Elmahata.Domain.Promotions;

public enum PriceDiscountSource : byte
{
    ProductOffer = 1,
    BasketExtra = 2,
    ManualLine = 3,
    ManualInvoice = 4,
    Coupon = 5,
}

public enum BenefitStatus : byte
{
    Reserved = 1,
    Consumed = 2,
    Released = 3,
    Restored = 4,
    Expired = 5,
}

public sealed class PriceDocument : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }
    public PromotionChannel Channel { get; set; }
    public int BranchId { get; set; }
    public long? SaleInvoiceId { get; set; }
    public Guid? WebOrderKey { get; set; }
    public int? CustomerId { get; set; }
    public int? AccountId { get; set; }
    public DateTime PricedAtUtc { get; set; }
    public string QuoteFingerprint { get; set; } = string.Empty;
    public decimal GoodsGross { get; set; }
    public decimal GoodsNet { get; set; }
    public decimal DeliveryFee { get; set; }
    public decimal Total { get; set; }
}

public sealed class PriceLine : IAppendOnly
{
    public long Id { get; set; }
    public long PriceDocumentId { get; set; }
    public PriceDocument Document { get; set; } = null!;
    public int LineNo { get; set; }
    public long? SaleInvoiceLineId { get; set; }
    public int VariantId { get; set; }
    public int Quantity { get; set; }
    public decimal BaseUnitPrice { get; set; }
    public decimal ChargedUnitPrice { get; set; }
    public decimal MinUnitPriceSnapshot { get; set; }
    public decimal NetAmount { get; set; }
    public bool IsBasketExtra { get; set; }
}

public sealed class DiscountAllocation : IAppendOnly
{
    public long Id { get; set; }
    public long PriceLineId { get; set; }
    public PriceLine Line { get; set; } = null!;
    public PriceDiscountSource Source { get; set; }
    public decimal Amount { get; set; }
    public string TitleSnapshot { get; set; } = string.Empty;
    public long? PromotionVersionId { get; set; }
    public long? CouponVersionId { get; set; }
    public long? TierId { get; set; }
    public long? BenefitUseId { get; set; }
}

public sealed class BenefitUse
{
    public long Id { get; set; }
    public long PriceDocumentId { get; set; }
    public PriceDocument Document { get; set; } = null!;
    public long? PromotionId { get; set; }
    public long? CouponId { get; set; }
    public int CustomerId { get; set; }
    public int? AccountId { get; set; }
    public BenefitStatus Status { get; set; }
    public DateTime? ReservedUntilUtc { get; set; }
    public long? ReusedFromId { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public DateTime UpdatedAtUtc { get; set; }
    public byte[] RowVersion { get; set; } = [];
}

public sealed class BenefitEvent : IAppendOnly
{
    public long Id { get; set; }
    public long BenefitUseId { get; set; }
    public BenefitUse Use { get; set; } = null!;
    public string EventKey { get; set; } = string.Empty;
    public BenefitStatus? FromStatus { get; set; }
    public BenefitStatus ToStatus { get; set; }
    public DateTime OccurredAtUtc { get; set; }
    public int? ActorId { get; set; }
    public string? Reason { get; set; }
    public string? CorrectionKey { get; set; }
}
