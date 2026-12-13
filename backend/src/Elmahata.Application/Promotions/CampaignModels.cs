using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Promotions;

namespace Elmahata.Application.Promotions;

public sealed record CampaignScope(PromotionChannel Channel, PromotionKind Kind);

public sealed record CampaignTargetInput(int VariantId, OfferPriceMode? Mode, decimal? Value);

public sealed record CampaignTierInput(decimal Threshold, int ExtraVariantId, OfferPriceMode Mode, decimal Value);

public sealed record CampaignTermsInput(
    string Name, DateTime StartsAtUtc, DateTime EndsAtUtc, PromotionDisplayPeriod DisplayPeriod,
    int? CustomerLimit, bool AllBasketGoods, IReadOnlyList<CampaignTargetInput>? Targets, IReadOnlyList<CampaignTierInput>? Tiers);

public sealed record CreateCampaignRequest(int? BranchId, bool AllBranches, CampaignTermsInput Terms);

public sealed record UpdateCampaignRequest(int ExpectedVersionNo, CampaignTermsInput Terms);

public sealed record CampaignVersionRequest(int ExpectedVersionNo);

public sealed class CampaignListQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public PromotionDisplayPeriod? DisplayPeriod { get; init; }

    public bool ActiveOnly { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 25;
}

public sealed record CampaignListItem(
    long Id, int? BranchId, CampaignStatus Status, string Name, int LatestVersionNo, int? ActiveVersionNo,
    PromotionDisplayPeriod DisplayPeriod, DateTime StartsAtUtc, DateTime EndsAtUtc);

public sealed record CampaignDetails(
    long Id, int? BranchId, PromotionChannel Channel, PromotionKind Kind, CampaignStatus Status,
    long VersionId, int VersionNo, int? ActiveVersionNo, DateTime? PublishedAtUtc, DateTime? SupersededAtUtc,
    CampaignTermsInput Terms);

public sealed record CampaignVariant(
    int VariantId, int ProductId, string ProductName, string VariantName, string? PrimaryCode,
    decimal BaseUnitPrice, decimal MinimumUnitPrice);

public sealed record CampaignProductQuote(
    int VariantId, decimal BaseUnitPrice, decimal MinimumUnitPrice, PromotionPrice Price, decimal? ProposedUnitPrice = null);

public sealed record BasketGoodsInput(int VariantId, int Quantity);

public sealed record BasketCampaignRequest(int? BranchId, int? CustomerId, IReadOnlyList<BasketGoodsInput> Goods);

public sealed record BasketCampaignQuote(long CampaignId, long VersionId, long TierId, decimal Threshold, CampaignProductQuote Extra);
