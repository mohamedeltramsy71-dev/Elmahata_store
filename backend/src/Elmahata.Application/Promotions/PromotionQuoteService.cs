using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Promotions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Promotions;

public sealed class PromotionQuoteService(
    IAppDbContext db, IClock clock, StockBranchResolver branches, CampaignCatalog catalog, PromotionCampaignService campaigns)
{
    private static readonly IReadOnlySet<int> NoCustomers = new HashSet<int>();
    private static readonly Error InvalidBasket = Error.Validation("راجع متغيرات السلة وكمياتها.", "campaign_basket_invalid");

    public async Task<Result<CampaignProductQuote>> ActiveProductAsync(
        CampaignScope scope, int variantId, int? branchId, int? customerId, CancellationToken token)
    {
        if (variantId < 1) return Result<CampaignProductQuote>.Failure(PromotionCampaignService.UnavailableVariant);
        var context = await ContextAsync(scope.Channel, branchId, customerId, token);
        if (context.IsFailure) return Result<CampaignProductQuote>.Failure(context.Error);
        var prices = await catalog.PricesAsync(scope.Channel, [variantId], token);
        if (!prices.TryGetValue(variantId, out var price))
            return Result<CampaignProductQuote>.Failure(PromotionCampaignService.UnavailableVariant);
        var offers = await ProductOffersAsync(context.Value, [variantId], token);
        return Result<CampaignProductQuote>.Success(PriceProduct(context.Value, variantId, price, offers));
    }

    public async Task<Result<IReadOnlyList<CampaignProductQuote>>> PreviewProductAsync(CampaignScope scope, long id, CancellationToken token)
    {
        var campaign = await campaigns.GetAsync(scope, id, token);
        if (campaign.IsFailure) return Result<IReadOnlyList<CampaignProductQuote>>.Failure(campaign.Error);
        var draft = campaign.Value;
        var resolved = await ContextAsync(scope.Channel, draft.BranchId, null, token);
        if (resolved.IsFailure) return Result<IReadOnlyList<CampaignProductQuote>>.Failure(resolved.Error);
        var context = PreviewContext(resolved.Value, draft);
        var terms = PreviewTerms(context, draft);
        var targets = draft.Terms.Targets!;
        var ids = targets.Select(target => target.VariantId).ToArray();
        var prices = await catalog.PricesAsync(scope.Channel, ids, token);
        if (prices.Count != targets.Count)
            return Result<IReadOnlyList<CampaignProductQuote>>.Failure(PromotionCampaignService.UnavailableVariant);

        var active = (await ProductOffersAsync(context, ids, token))
            .Where(offer => offer.Terms.PromotionId != id).ToLookup(offer => offer.VariantId);
        var result = targets.Select(target =>
        {
            var price = prices[target.VariantId];
            decimal proposed = price.Offered(target.Mode!.Value, target.Value!.Value);
            var candidate = new ProductOffer(terms, target.VariantId, new(target.Mode.Value, target.Value.Value), NoCustomers);
            var quote = PriceProduct(context, target.VariantId, price, active[target.VariantId].Append(candidate));
            return quote with { ProposedUnitPrice = proposed };
        }).ToArray();
        return Result<IReadOnlyList<CampaignProductQuote>>.Success(result);
    }

    public async Task<Result<IReadOnlyList<BasketCampaignQuote>>> QuoteBasketAsync(
        long? draftId, BasketCampaignRequest request, CancellationToken token)
    {
        if (request.Goods is null ||
            request.Goods.Any(line => line is null || line.VariantId <= 0 || line.Quantity <= 0))
            return Result<IReadOnlyList<BasketCampaignQuote>>.Failure(InvalidBasket);

        CampaignDetails? draft = null;
        if (draftId is long id)
        {
            var result = await campaigns.GetAsync(new(PromotionChannel.Web, PromotionKind.BasketExtra), id, token);
            if (result.IsFailure) return Result<IReadOnlyList<BasketCampaignQuote>>.Failure(result.Error);
            draft = result.Value;
            if (draft.BranchId is int branchId && request.BranchId is int requested && requested != branchId)
                return Result<IReadOnlyList<BasketCampaignQuote>>.Failure(InvalidBasket);
        }

        var resolved = await ContextAsync(PromotionChannel.Web, draft?.BranchId ?? request.BranchId, request.CustomerId, token);
        if (resolved.IsFailure) return Result<IReadOnlyList<BasketCampaignQuote>>.Failure(resolved.Error);
        var context = draft is null ? resolved.Value : PreviewContext(resolved.Value, draft);
        var offers = await BasketOffersAsync(context, draft, token);
        var ids = request.Goods.Select(line => line.VariantId).Distinct().ToArray();
        var extraIds = offers.SelectMany(offer => offer.Tiers).Select(tier => tier.ExtraVariantId);
        var prices = await catalog.PricesAsync(context.Channel, ids.Concat(extraIds), token);
        if (ids.Any(id => !prices.ContainsKey(id)))
            return Result<IReadOnlyList<BasketCampaignQuote>>.Failure(PromotionCampaignService.UnavailableVariant);

        var productOffers = await ProductOffersAsync(context, prices.Keys.ToArray(), token);
        var productsByVariant = productOffers.ToLookup(offer => offer.VariantId);
        var goods = request.Goods.Select(line => new BasketPriceLine(line.VariantId, line.Quantity,
            PriceProduct(context, line.VariantId, prices[line.VariantId], productsByVariant[line.VariantId]).Price.UnitPrice)).ToArray();
        var results = new List<BasketCampaignQuote>();
        foreach (var offer in offers)
        {
            var tier = PromotionCalculator.SelectTier(offer, context, goods);
            if (tier is null || !prices.TryGetValue(tier.ExtraVariantId, out var price) ||
                (draft is null && !price.Accepts(tier.Price.Mode, tier.Price.Value))) continue;
            var winner = PromotionCalculator.PriceBasketExtra(context, tier.ExtraVariantId, price.Base, price.Minimum,
                productsByVariant[tier.ExtraVariantId], [offer], goods);
            results.Add(new BasketCampaignQuote(offer.Terms.PromotionId, offer.Terms.VersionId, tier.Id, tier.Threshold,
                new(tier.ExtraVariantId, price.Base, price.Minimum, winner, price.Offered(tier.Price.Mode, tier.Price.Value))));
        }

        return Result<IReadOnlyList<BasketCampaignQuote>>.Success(results);
    }

    private async Task<Result<PromotionContext>> ContextAsync(PromotionChannel channel, int? branchId, int? customerId, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure) return Result<PromotionContext>.Failure(branch.Error);
        if (!await db.Branches.AnyAsync(row => row.Id == branch.Value && row.IsActive, token))
            return Result<PromotionContext>.Failure(Error.Conflict("فرع الحملة غير نشط.", "campaign_branch_inactive"));
        if (customerId is int id && !await db.Customers.AnyAsync(customer => customer.Id == id && customer.IsActive, token))
            return Result<PromotionContext>.Failure(Error.Validation("العميل المحدد غير متاح.", "campaign_customer_unavailable"));
        return Result<PromotionContext>.Success(new(channel, branch.Value, customerId, Utc(clock.UtcNow)));
    }

    internal async Task<ProductOffer[]> ProductOffersAsync(PromotionContext context, int[] ids, CancellationToken token, bool trustedWebOrder = false)
    {
        if (ids.Length == 0) return [];
        var versions = ActiveVersions(context, PromotionKind.Product, trustedWebOrder);
        var targets = trustedWebOrder ? db.PromotionTargets.IgnoreQueryFilters() : db.PromotionTargets;
        var rows = await (from target in targets.AsNoTracking()
            join version in versions on target.VersionId equals version.Id
            where ids.Contains(target.VariantId) && target.Mode != null && target.Value != null
            select new { Target = target, Version = version, version.Promotion.BranchId })
            .ToListAsync(token);
        var users = await UsedSeatsAsync(rows.Select(row => row.Version), context, token);
        return rows.Select(row => new ProductOffer(Terms(row.Version, context.Channel, row.BranchId), row.Target.VariantId,
            new OfferPrice(row.Target.Mode!.Value, row.Target.Value!.Value), users.GetValueOrDefault(row.Version.PromotionId) ?? NoCustomers))
            .ToArray();
    }

    internal async Task<BasketOffer[]> BasketOffersAsync(PromotionContext context, CampaignDetails? draft, CancellationToken token,
        bool trustedWebOrder = false)
    {
        var versions = draft is null
            ? ActiveVersions(context, PromotionKind.BasketExtra, trustedWebOrder)
            : db.PromotionVersions.AsNoTracking().Where(version => version.Id == draft.VersionId);
        var rows = await versions.OrderBy(version => version.PromotionId)
            .Select(version => new { Version = version, version.Promotion.BranchId })
            .ToListAsync(token);
        var ids = rows.Select(row => row.Version.Id).ToArray();
        if (ids.Length == 0) return [];
        var tierRows = trustedWebOrder ? db.BasketTiers.IgnoreQueryFilters() : db.BasketTiers;
        var targetRows = trustedWebOrder ? db.PromotionTargets.IgnoreQueryFilters() : db.PromotionTargets;
        var tiers = (await tierRows.AsNoTracking().Where(tier => ids.Contains(tier.VersionId)).ToListAsync(token))
            .ToLookup(tier => tier.VersionId);
        var targets = (await targetRows.AsNoTracking().Where(target => ids.Contains(target.VersionId)).ToListAsync(token))
            .ToLookup(target => target.VersionId);
        var users = await UsedSeatsAsync(draft is null ? rows.Select(row => row.Version) : [], context, token);
        return rows.Select(row =>
        {
            var version = row.Version;
            var terms = draft is null ? Terms(version, context.Channel, row.BranchId) : PreviewTerms(context, draft);
            return new BasketOffer(terms, version.AllBasketGoods ? null : targets[version.Id].Select(target => target.VariantId).ToHashSet(),
                tiers[version.Id].Select(tier => new BasketTier(tier.Id, tier.Threshold, tier.ExtraVariantId, new(tier.Mode, tier.Value))),
                users.GetValueOrDefault(version.PromotionId) ?? NoCustomers);
        }).ToArray();
    }

    private IQueryable<PromotionVersion> ActiveVersions(PromotionContext context, PromotionKind kind, bool trustedWebOrder)
    {
        var now = context.PricedAt.UtcDateTime;
        var versions = trustedWebOrder ? db.PromotionVersions.IgnoreQueryFilters() : db.PromotionVersions;
        return versions.AsNoTracking().Where(version => version.Promotion.Channel == context.Channel &&
            version.Promotion.Kind == kind && version.Promotion.Status == CampaignStatus.Enabled &&
            (version.Promotion.BranchId == null || version.Promotion.BranchId == context.BranchId) &&
            version.PublishedAtUtc <= now && version.StartsAtUtc <= now && now < version.EndsAtUtc &&
            (version.SupersededAtUtc == null || now < version.SupersededAtUtc));
    }

    private async Task<Dictionary<long, IReadOnlySet<int>>> UsedSeatsAsync(
        IEnumerable<PromotionVersion> versions, PromotionContext context, CancellationToken token)
    {
        var ids = versions.Where(version => version.CustomerLimit != null).Select(version => version.PromotionId).Distinct().ToArray();
        if (ids.Length == 0 || context.CustomerId is null) return [];
        var now = context.PricedAt.UtcDateTime;
        var uses = await db.BenefitUses.IgnoreQueryFilters().AsNoTracking()
            .Where(use => use.PromotionId.HasValue && ids.Contains(use.PromotionId.Value) &&
                (use.Status == BenefitStatus.Consumed || (use.Status == BenefitStatus.Reserved && use.ReservedUntilUtc > now)))
            .Select(use => new { Id = use.PromotionId!.Value, use.CustomerId }).Distinct().ToListAsync(token);
        return uses.GroupBy(use => use.Id).ToDictionary(group => group.Key,
            group => (IReadOnlySet<int>)group.Select(use => use.CustomerId).ToHashSet());
    }

    private static CampaignProductQuote PriceProduct(
        PromotionContext context, int variantId, CampaignCatalog.CatalogPrice price, IEnumerable<ProductOffer> offers) =>
        new(variantId, price.Base, price.Minimum,
            PromotionCalculator.BestUnitPrice(context, variantId, price.Base, price.Minimum, offers));

    private static PromotionTerms Terms(PromotionVersion version, PromotionChannel channel, int? branchId) =>
        new(version.PromotionId, version.Id, channel, branchId, Utc(version.StartsAtUtc), Utc(version.EndsAtUtc),
            version.PublishedAtUtc is DateTime published ? Utc(published) : null, customerLimit: version.CustomerLimit,
            supersededAt: version.SupersededAtUtc is DateTime superseded ? Utc(superseded) : null);

    private static PromotionContext PreviewContext(PromotionContext context, CampaignDetails draft) =>
        Utc(draft.Terms.StartsAtUtc) > context.PricedAt ? context with { PricedAt = Utc(draft.Terms.StartsAtUtc) } : context;

    private static PromotionTerms PreviewTerms(PromotionContext context, CampaignDetails draft) =>
        new(draft.Id, draft.VersionId, context.Channel, draft.BranchId,
            DateTimeOffset.MinValue, DateTimeOffset.MaxValue, context.PricedAt);

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));
}
