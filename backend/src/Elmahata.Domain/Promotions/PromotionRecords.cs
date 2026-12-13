namespace Elmahata.Domain.Promotions;

public enum PromotionKind : byte { Product = 1, BasketExtra = 2 }

public enum CampaignStatus : byte { Draft = 1, Enabled = 2, Disabled = 3 }

public enum PromotionDisplayPeriod : byte { Daily = 1, Weekly = 2, Monthly = 3, Seasonal = 4, Custom = 5 }

public sealed class Promotion
{
    public long Id { get; set; }
    public PromotionChannel Channel { get; set; }
    public int? BranchId { get; set; }
    public PromotionKind Kind { get; set; }
    public CampaignStatus Status { get; set; } = CampaignStatus.Draft;
    public byte[] RowVersion { get; set; } = [];
}

public sealed class PromotionVersion
{
    public long Id { get; set; }
    public long PromotionId { get; set; }
    public Promotion Promotion { get; set; } = null!;
    public int VersionNo { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime StartsAtUtc { get; set; }
    public DateTime EndsAtUtc { get; set; }
    public DateTime CreatedAtUtc { get; set; }
    public int CreatedById { get; set; }
    public DateTime? PublishedAtUtc { get; set; }
    public DateTime? SupersededAtUtc { get; set; }
    public PromotionDisplayPeriod DisplayPeriod { get; set; }
    public int? CustomerLimit { get; set; }
    public bool AllBasketGoods { get; set; }
}

public sealed class PromotionTarget
{
    public long VersionId { get; set; }
    public PromotionVersion Version { get; set; } = null!;
    public int VariantId { get; set; }
    public OfferPriceMode? Mode { get; set; }
    public decimal? Value { get; set; }
}

public sealed class PromotionBasketTier
{
    public long Id { get; set; }
    public long VersionId { get; set; }
    public PromotionVersion Version { get; set; } = null!;
    public decimal Threshold { get; set; }
    public int ExtraVariantId { get; set; }
    public OfferPriceMode Mode { get; set; }
    public decimal Value { get; set; }
}
