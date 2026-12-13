using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Common;
using Elmahata.Domain.Promotions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Promotions;

public sealed class PromotionCampaignService(
    IAppDbContext db, ICurrentUser actor, IClock clock, IActivityLogger activity, IPromotionBenefitLock locks,
    StockBranchResolver branches, CampaignCatalog catalog)
{
    internal static readonly Error Missing = Error.NotFound("الحملة غير موجودة.", "campaign_not_found");
    private static readonly Error ScopeDenied = Error.Forbidden("نطاق الحملة غير متاح لهذا الحساب.");
    private static readonly Error Stale = Error.Conflict("تغير إصدار الحملة. أعد تحميل الحملة قبل المتابعة.", "campaign_changed");
    private static readonly Error Invalid = Error.Validation("راجع مدة الحملة وشروطها والأصناف المحددة.", "campaign_invalid");
    internal static readonly Error UnavailableVariant = Error.Validation("أحد المتغيرات غير متاح للبيع.", "campaign_variant_unavailable");
    private static readonly Error BadPrice = Error.Conflict("أحد الأسعار لا يقدم تخفيضًا صالحًا فوق الحد الأدنى.", "campaign_price_invalid");

    public async Task<Result<PagedResult<CampaignListItem>>> ListAsync(CampaignScope scope, CampaignListQuery query, CancellationToken token)
    {
        var campaigns = Campaigns(scope);
        if (query.BranchId is int branchId)
        {
            var branch = await branches.ResolveAsync(branchId, token);
            if (branch.IsFailure) return Result<PagedResult<CampaignListItem>>.Failure(branch.Error);
            campaigns = campaigns.Where(promotion => promotion.BranchId == null || promotion.BranchId == branch.Value);
        }

        var now = clock.UtcNow;
        var activeVersions = db.PromotionVersions.AsNoTracking().Where(version => version.Promotion.Status == CampaignStatus.Enabled &&
            version.PublishedAtUtc <= now && version.StartsAtUtc <= now && now < version.EndsAtUtc &&
            (version.SupersededAtUtc == null || now < version.SupersededAtUtc));
        var latestVersions = db.PromotionVersions.AsNoTracking().Where(version => !db.PromotionVersions
            .Any(other => other.PromotionId == version.PromotionId && other.VersionNo > version.VersionNo));
        var versions = query.ActiveOnly ? activeVersions : latestVersions;
        if (query.DisplayPeriod is { } period)
        {
            if (!Enum.IsDefined(period)) return Result<PagedResult<CampaignListItem>>.Failure(Invalid);
            versions = versions.Where(version => version.DisplayPeriod == period);
        }

        var matching = from promotion in campaigns
            join version in versions on promotion.Id equals version.PromotionId
            select new { Promotion = promotion, Version = version };
        int count = await matching.CountAsync(token);
        var rows = await matching.OrderByDescending(item => item.Promotion.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(item => new CampaignListItem(item.Promotion.Id, item.Promotion.BranchId, item.Promotion.Status, item.Version.Name,
                latestVersions.Where(version => version.PromotionId == item.Promotion.Id).Select(version => version.VersionNo).First(),
                activeVersions.Where(version => version.PromotionId == item.Promotion.Id).Max(version => (int?)version.VersionNo),
                item.Version.DisplayPeriod, item.Version.StartsAtUtc, item.Version.EndsAtUtc))
            .ToListAsync(token);
        return Result<PagedResult<CampaignListItem>>.Success(new(rows, query.Page, query.PageSize, count));
    }

    public async Task<Result<CampaignDetails>> GetAsync(CampaignScope scope, long id, CancellationToken token)
    {
        var promotion = await Campaigns(scope).SingleOrDefaultAsync(item => item.Id == id, token);
        if (promotion is null) return Result<CampaignDetails>.Failure(Missing);
        return Result<CampaignDetails>.Success(await DetailsAsync(promotion, token));
    }

    public async Task<Result<CampaignDetails>> CreateAsync(CampaignScope scope, CreateCampaignRequest request, CancellationToken token)
    {
        RequireTransaction();
        if (request.AllBranches && (!actor.HasAllBranchAccess || request.BranchId is not null))
        {
            return Result<CampaignDetails>.Failure(actor.HasAllBranchAccess ? Invalid : ScopeDenied);
        }

        int? branchId = null;
        if (!request.AllBranches)
        {
            var branch = await branches.ResolveAsync(request.BranchId, token);
            if (branch.IsFailure) return Result<CampaignDetails>.Failure(branch.Error);
            branchId = branch.Value;
        }

        var error = await ValidateDraftAsync(scope, request.Terms, token);
        if (error is not null) return Result<CampaignDetails>.Failure(error);

        var promotion = new Promotion { Channel = scope.Channel, Kind = scope.Kind, BranchId = branchId };
        db.Promotions.Add(promotion);
        AddVersion(promotion, request.Terms, 1);
        await db.SaveChangesAsync(token);
        Record(ActivityActions.PromotionCreated, promotion, 1);
        await db.SaveChangesAsync(token);
        return Result<CampaignDetails>.Success(await DetailsAsync(promotion, token));
    }

    public async Task<Result<CampaignDetails>> UpdateAsync(CampaignScope scope, long id, UpdateCampaignRequest request, CancellationToken token)
    {
        var locked = await LockAsync(scope, id, request.ExpectedVersionNo, token);
        if (locked.IsFailure) return Result<CampaignDetails>.Failure(locked.Error);
        var error = await ValidateDraftAsync(scope, request.Terms, token);
        if (error is not null) return Result<CampaignDetails>.Failure(error);

        var (promotion, latest) = locked.Value;
        int versionNo = checked(latest.VersionNo + 1);
        AddVersion(promotion, request.Terms, versionNo);
        Record(ActivityActions.PromotionUpdated, promotion, versionNo, latest.VersionNo);
        await db.SaveChangesAsync(token);
        return Result<CampaignDetails>.Success(await DetailsAsync(promotion, token));
    }

    public async Task<Result<CampaignDetails>> ChangePublicationAsync(
        CampaignScope scope, long id, CampaignVersionRequest request, bool publish, CancellationToken token)
    {
        var locked = await LockAsync(scope, id, request.ExpectedVersionNo, token);
        if (locked.IsFailure) return Result<CampaignDetails>.Failure(locked.Error);
        var (promotion, latest) = locked.Value;
        var now = clock.UtcNow;

        if (publish)
        {
            if (latest.PublishedAtUtc is not null || latest.EndsAtUtc <= now)
                return Result<CampaignDetails>.Failure(Error.Conflict("أنشئ إصدارًا جديدًا صالحًا قبل النشر.", "campaign_not_publishable"));
            if (promotion.BranchId is int branch && !await db.Branches.AnyAsync(row => row.Id == branch && row.IsActive, token))
                return Result<CampaignDetails>.Failure(Error.Conflict("فرع الحملة غير نشط.", "campaign_branch_inactive"));

            var terms = await TermsAsync(latest, token);
            var prices = await catalog.PricesAsync(scope.Channel, VariantIds(terms), token);
            if (VariantIds(terms).Any(id => !prices.ContainsKey(id)))
                return Result<CampaignDetails>.Failure(UnavailableVariant);
            if (terms.Targets!.Any(target => target.Mode is { } mode && !prices[target.VariantId].Accepts(mode, target.Value!.Value)) ||
                terms.Tiers!.Any(tier => !prices[tier.ExtraVariantId].Accepts(tier.Mode, tier.Value)))
                return Result<CampaignDetails>.Failure(BadPrice);
        }
        else if (promotion.Status == CampaignStatus.Disabled)
        {
            return Result<CampaignDetails>.Success(await DetailsAsync(promotion, token));
        }

        var oldStatus = promotion.Status;
        var effective = publish && latest.StartsAtUtc > now ? latest.StartsAtUtc : now;
        var previous = await db.PromotionVersions.Where(version => version.PromotionId == id &&
            version.PublishedAtUtc != null && (version.SupersededAtUtc == null || version.SupersededAtUtc > effective))
            .ToListAsync(token);
        foreach (var version in previous)
        {
            version.SupersededAtUtc = effective;
        }

        if (publish) latest.PublishedAtUtc = now;
        promotion.Status = publish ? CampaignStatus.Enabled : CampaignStatus.Disabled;
        Record(publish ? ActivityActions.PromotionPublished : ActivityActions.PromotionStopped, promotion, latest.VersionNo,
            oldStatus: oldStatus);
        await db.SaveChangesAsync(token);
        return Result<CampaignDetails>.Success(await DetailsAsync(promotion, token));
    }

    private IQueryable<Promotion> Campaigns(CampaignScope scope) => db.Promotions.AsNoTracking()
        .Where(promotion => promotion.Channel == scope.Channel && promotion.Kind == scope.Kind);

    private async Task<Result<(Promotion Promotion, PromotionVersion Version)>> LockAsync(
        CampaignScope scope, long id, int expectedVersion, CancellationToken token)
    {
        RequireTransaction();
        var header = await Campaigns(scope).SingleOrDefaultAsync(row => row.Id == id, token);
        if (header is null) return Result<(Promotion, PromotionVersion)>.Failure(Missing);
        if (!actor.HasAllBranchAccess && (header.BranchId is null || header.BranchId != actor.BranchId))
            return Result<(Promotion, PromotionVersion)>.Failure(ScopeDenied);

        await locks.AcquireAsync(header.BranchId, [id], [], [], token);
        var promotion = await db.Promotions.SingleAsync(row => row.Id == id, token);
        var latest = await db.PromotionVersions.Where(version => version.PromotionId == id)
            .OrderByDescending(version => version.VersionNo).FirstAsync(token);
        return latest.VersionNo == expectedVersion
            ? Result<(Promotion, PromotionVersion)>.Success((promotion, latest))
            : Result<(Promotion, PromotionVersion)>.Failure(Stale);
    }

    private async Task<CampaignDetails> DetailsAsync(Promotion promotion, CancellationToken token)
    {
        var all = db.PromotionVersions.AsNoTracking().Where(version => version.PromotionId == promotion.Id);
        var latest = await all.OrderByDescending(version => version.VersionNo).FirstAsync(token);
        var now = clock.UtcNow;
        int? active = promotion.Status == CampaignStatus.Enabled
            ? await all.Where(version => version.PublishedAtUtc <= now && version.StartsAtUtc <= now && now < version.EndsAtUtc &&
                    (version.SupersededAtUtc == null || now < version.SupersededAtUtc))
                .MaxAsync(version => (int?)version.VersionNo, token)
            : null;
        return new CampaignDetails(promotion.Id, promotion.BranchId, promotion.Channel, promotion.Kind, promotion.Status,
            latest.Id, latest.VersionNo, active, latest.PublishedAtUtc, latest.SupersededAtUtc, await TermsAsync(latest, token));
    }

    private async Task<CampaignTermsInput> TermsAsync(PromotionVersion version, CancellationToken token)
    {
        var targets = await db.PromotionTargets.AsNoTracking().Where(row => row.VersionId == version.Id)
            .OrderBy(row => row.VariantId).Select(row => new CampaignTargetInput(row.VariantId, row.Mode, row.Value)).ToListAsync(token);
        var tiers = await db.BasketTiers.AsNoTracking().Where(row => row.VersionId == version.Id)
            .OrderBy(row => row.Threshold).Select(row => new CampaignTierInput(row.Threshold, row.ExtraVariantId, row.Mode, row.Value))
            .ToListAsync(token);
        return new CampaignTermsInput(version.Name, version.StartsAtUtc, version.EndsAtUtc, version.DisplayPeriod,
            version.CustomerLimit, version.AllBasketGoods, targets, tiers);
    }

    private async Task<Error?> ValidateDraftAsync(CampaignScope scope, CampaignTermsInput? terms, CancellationToken token)
    {
        if (terms is null || string.IsNullOrWhiteSpace(terms.Name) || terms.Name.Trim().Length > 160 ||
            terms.StartsAtUtc.Kind != DateTimeKind.Utc || terms.EndsAtUtc.Kind != DateTimeKind.Utc ||
            terms.StartsAtUtc >= terms.EndsAtUtc || terms.EndsAtUtc <= clock.UtcNow ||
            !Enum.IsDefined(terms.DisplayPeriod) || terms.CustomerLimit is <= 0)
            return Invalid;

        var targets = terms.Targets ?? [];
        var tiers = terms.Tiers ?? [];
        if (targets.Any(target => target is null || target.VariantId <= 0) ||
            tiers.Any(tier => tier is null) || targets.Select(target => target.VariantId).Distinct().Count() != targets.Count)
            return Invalid;

        bool valid = scope.Kind == PromotionKind.Product
            ? !terms.AllBasketGoods && tiers.Count == 0 && targets.Count > 0 && targets.All(target => ValidOffer(target.Mode, target.Value))
            : tiers.Count > 0 && terms.AllBasketGoods == (targets.Count == 0) &&
                targets.All(target => target.Mode is null && target.Value is null) &&
                tiers.Select(tier => tier.Threshold).Distinct().Count() == tiers.Count &&
                tiers.All(tier => tier.ExtraVariantId > 0 && tier.Threshold > 0m && ValidAmount(tier.Threshold) && ValidOffer(tier.Mode, tier.Value));
        if (!valid) return Invalid;

        var ids = VariantIds(terms).Distinct().ToArray();
        var prices = await catalog.PricesAsync(scope.Channel, ids, token);
        return prices.Count == ids.Length ? null : UnavailableVariant;
    }

    private static bool ValidOffer(OfferPriceMode? mode, decimal? value) => value is { } amount && ValidAmount(amount) &&
        (mode == OfferPriceMode.FixedPrice || (mode == OfferPriceMode.Percentage && amount is > 0m and <= 100m));

    private static bool ValidAmount(decimal amount) => amount is >= 0m and <= 9_999_999_999_999_999.99m && amount == Money.Round2(amount);

    private static IEnumerable<int> VariantIds(CampaignTermsInput terms) =>
        (terms.Targets ?? []).Select(target => target.VariantId).Concat((terms.Tiers ?? []).Select(tier => tier.ExtraVariantId));

    private void AddVersion(Promotion promotion, CampaignTermsInput terms, int number)
    {
        var version = new PromotionVersion
        {
            Promotion = promotion, VersionNo = number, Name = terms.Name.Trim(), StartsAtUtc = terms.StartsAtUtc,
            EndsAtUtc = terms.EndsAtUtc, CreatedAtUtc = clock.UtcNow, CreatedById = actor.UserId!.Value,
            DisplayPeriod = terms.DisplayPeriod, CustomerLimit = terms.CustomerLimit, AllBasketGoods = terms.AllBasketGoods,
        };
        db.PromotionVersions.Add(version);
        db.PromotionTargets.AddRange((terms.Targets ?? []).Select(target => new PromotionTarget
        {
            Version = version, VariantId = target.VariantId, Mode = target.Mode, Value = target.Value,
        }));
        db.BasketTiers.AddRange((terms.Tiers ?? []).Select(tier => new PromotionBasketTier
        {
            Version = version, Threshold = tier.Threshold, ExtraVariantId = tier.ExtraVariantId, Mode = tier.Mode, Value = tier.Value,
        }));
    }

    private void Record(string action, Promotion promotion, int versionNo, int? oldVersion = null, CampaignStatus? oldStatus = null) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.Promotion, promotion.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actor.UserId, promotion.BranchId),
            OldValues = oldVersion is null && oldStatus is null ? null : new { VersionNo = oldVersion, Status = oldStatus },
            NewValues = new { VersionNo = versionNo, promotion.Status, promotion.Channel, promotion.Kind },
        });

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null || actor.UserId is null)
            throw new InvalidOperationException("Campaign changes require a staff actor and an active transaction.");
    }
}
