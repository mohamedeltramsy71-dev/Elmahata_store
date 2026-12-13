using Elmahata.Domain.Common;
using Elmahata.Domain.Sales;

namespace Elmahata.Domain.Promotions;

public enum OfferPriceMode : byte
{
    Percentage = 1,
    FixedPrice = 2,
}

public sealed class OfferPrice
{
    public OfferPrice(OfferPriceMode mode, decimal value)
    {
        SalesMoney.Amount(value, nameof(value));
        if (!Enum.IsDefined(mode) || (mode == OfferPriceMode.Percentage && value is <= 0m or > 100m))
        {
            throw new ArgumentException("An offer requires a fixed price or a positive percentage up to 100.");
        }

        Mode = mode;
        Value = value;
    }

    public OfferPriceMode Mode { get; }
    public decimal Value { get; }

    internal decimal Calculate(decimal basePrice) =>
        Mode == OfferPriceMode.Percentage ? Money.ApplyDiscount(basePrice, Value) : Value;
}

public sealed record ProductOffer(PromotionTerms Terms, int VariantId, OfferPrice Price, IReadOnlySet<int> ActiveCustomerIds);

public sealed record BasketPriceLine(int VariantId, int Quantity, decimal ChargedUnitPrice, bool IsBasketExtra = false);

public sealed record BasketTier(long Id, decimal Threshold, int ExtraVariantId, OfferPrice Price);

public sealed class BasketOffer
{
    public BasketOffer(
        PromotionTerms terms, IReadOnlySet<int>? qualifyingVariantIds, IEnumerable<BasketTier> tiers,
        IReadOnlySet<int> activeCustomerIds)
    {
        ArgumentNullException.ThrowIfNull(terms);
        ArgumentNullException.ThrowIfNull(tiers);
        ArgumentNullException.ThrowIfNull(activeCustomerIds);
        if (terms.Channel != PromotionChannel.Web ||
            (qualifyingVariantIds is not null && (qualifyingVariantIds.Count == 0 || qualifyingVariantIds.Any(id => id <= 0))))
        {
            throw new ArgumentException("A basket offer requires the web channel and a valid goods scope.");
        }

        var ordered = tiers.OrderByDescending(tier => tier.Threshold).ToArray();
        if (ordered.Length == 0 || ordered.Select(tier => tier.Threshold).Distinct().Count() != ordered.Length)
        {
            throw new ArgumentException("Basket tier thresholds must be present and distinct.", nameof(tiers));
        }

        foreach (var tier in ordered)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tier.Id);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tier.ExtraVariantId);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(tier.Threshold);
            SalesMoney.Amount(tier.Threshold, nameof(tier.Threshold));
            ArgumentNullException.ThrowIfNull(tier.Price);
        }

        Terms = terms;
        QualifyingVariantIds = qualifyingVariantIds?.ToHashSet();
        Tiers = Array.AsReadOnly(ordered);
        ActiveCustomerIds = activeCustomerIds;
    }

    public PromotionTerms Terms { get; }
    public IReadOnlySet<int>? QualifyingVariantIds { get; }
    public IReadOnlyList<BasketTier> Tiers { get; }
    public IReadOnlySet<int> ActiveCustomerIds { get; }
}

public sealed record PromotionPrice(
    decimal UnitPrice, bool IsManual = false, long? PromotionId = null, long? VersionId = null, long? TierId = null);

public static class PromotionCalculator
{
    public static decimal BaseUnitPrice(PromotionChannel channel, decimal salePrice, decimal? webPrice) =>
        channel switch
        {
            PromotionChannel.Store => salePrice,
            PromotionChannel.Web => webPrice ?? salePrice,
            _ => throw new ArgumentOutOfRangeException(nameof(channel)),
        };

    public static BasketTier? SelectTier(BasketOffer offer, PromotionContext context, IEnumerable<BasketPriceLine> lines)
    {
        ArgumentNullException.ThrowIfNull(offer);
        ArgumentNullException.ThrowIfNull(lines);
        if (!offer.Terms.IsEligible(context, offer.ActiveCustomerIds))
        {
            return null;
        }

        decimal subtotal = 0m;
        foreach (var line in lines)
        {
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(line.VariantId);
            ArgumentOutOfRangeException.ThrowIfNegativeOrZero(line.Quantity);
            SalesMoney.Amount(line.ChargedUnitPrice, nameof(line.ChargedUnitPrice));
            if (!line.IsBasketExtra && (offer.QualifyingVariantIds is null || offer.QualifyingVariantIds.Contains(line.VariantId)))
            {
                subtotal += line.Quantity * line.ChargedUnitPrice;
            }
        }

        return offer.Tiers.FirstOrDefault(tier => tier.Threshold <= subtotal);
    }

    public static PromotionPrice BestUnitPrice(
        PromotionContext context, int variantId, decimal baseUnitPrice, decimal minimumUnitPrice,
        IEnumerable<ProductOffer> productOffers, decimal? authorizedManualUnitPrice = null)
    {
        return ChoosePrice(context, variantId, baseUnitPrice, minimumUnitPrice, productOffers, [], authorizedManualUnitPrice);
    }

    /// <summary>Prices the single extra unit, recalculating tiers from the current basket.</summary>
    public static PromotionPrice PriceBasketExtra(
        PromotionContext context, int variantId, decimal baseUnitPrice, decimal minimumUnitPrice,
        IEnumerable<ProductOffer> productOffers, IEnumerable<BasketOffer> basketOffers, IEnumerable<BasketPriceLine> lines)
    {
        ArgumentNullException.ThrowIfNull(basketOffers);
        ArgumentNullException.ThrowIfNull(lines);
        var basket = lines.ToArray();
        var matching = basketOffers.Select(offer => (Offer: offer, Tier: SelectTier(offer, context, basket)))
            .Where(match => match.Tier?.ExtraVariantId == variantId)
            .Select(match => new Candidate(match.Offer.Terms, match.Tier!.Price, match.Tier.Id));
        return ChoosePrice(context, variantId, baseUnitPrice, minimumUnitPrice, productOffers, matching, null);
    }

    private static PromotionPrice ChoosePrice(
        PromotionContext context, int variantId, decimal baseUnitPrice, decimal minimumUnitPrice,
        IEnumerable<ProductOffer> productOffers, IEnumerable<Candidate> basketPrices, decimal? manualUnitPrice)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(productOffers);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(variantId);
        SalesMoney.Amount(baseUnitPrice, nameof(baseUnitPrice));
        SalesMoney.Amount(minimumUnitPrice, nameof(minimumUnitPrice));

        var winner = productOffers
            .Where(offer => offer.VariantId == variantId && offer.Terms.IsEligible(context, offer.ActiveCustomerIds))
            .Select(offer => new Candidate(offer.Terms, offer.Price, null))
            .Concat(basketPrices)
            .Select(candidate => (Candidate: candidate, Amount: candidate.Price.Calculate(baseUnitPrice)))
            .Where(item => item.Amount < baseUnitPrice && item.Amount >= minimumUnitPrice)
            .OrderBy(item => item.Amount)
            .ThenBy(item => item.Candidate.Terms.CustomerLimit.HasValue)
            .ThenBy(item => item.Candidate.Terms.PromotionId)
            .FirstOrDefault();
        decimal chosenPrice = winner.Candidate is null ? baseUnitPrice : winner.Amount;

        if (manualUnitPrice is { } manual)
        {
            SalesMoney.Amount(manual, nameof(manualUnitPrice));
            if (context.Channel != PromotionChannel.Store)
            {
                throw new ArgumentException("An authorized manual price is available for store sales.", nameof(manualUnitPrice));
            }

            // The caller must authorize an override of the minimum independently of automatic offers.
            if (manual < chosenPrice)
            {
                return new PromotionPrice(manual, IsManual: true);
            }
        }

        return winner.Candidate is null
            ? new PromotionPrice(chosenPrice)
            : new PromotionPrice(chosenPrice, PromotionId: winner.Candidate.Terms.PromotionId,
                VersionId: winner.Candidate.Terms.VersionId, TierId: winner.Candidate.TierId);
    }

    private sealed record Candidate(PromotionTerms Terms, OfferPrice Price, long? TierId);
}
