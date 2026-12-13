using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Promotions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Promotions;

public sealed class CouponAdministration(
    IAppDbContext db, IClock clock, ICurrentUser actor, IActivityLogger activity, IPromotionBenefitLock locks, ISaveConflictDetector conflicts)
{
    private static readonly Error Missing = Error.NotFound("القسيمة غير موجودة.", "coupon_not_found");
    private static readonly Error Invalid = Error.Validation("راجع شروط القسيمة والبيانات المدخلة.", "coupon_invalid");
    private static readonly Error Changed = Error.Conflict("تغير إصدار القسيمة.", "coupon_changed");

    public async Task<PagedResult<CouponDetails>> ListAsync(CouponListQuery query, CancellationToken token)
    {
        var coupons = db.Coupons.AsNoTracking();
        int total = await coupons.CountAsync(token);
        var rows = await coupons.OrderByDescending(coupon => coupon.Id).Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize).Select(coupon => new
            {
                Coupon = coupon,
                Version = db.CouponVersions.Where(version => version.CouponId == coupon.Id)
                    .OrderByDescending(version => version.VersionNo).First(),
            }).ToListAsync(token);
        return new(rows.Select(row => Details(row.Coupon, row.Version)).ToArray(), query.Page, query.PageSize, total);
    }

    public async Task<Result<CouponDetails>> GetAsync(long id, CancellationToken token)
    {
        var coupon = await db.Coupons.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, token);
        return coupon is null ? Result<CouponDetails>.Failure(Missing)
            : Result<CouponDetails>.Success(Details(coupon, await LatestAsync(id, tracked: false, token)));
    }

    public async Task<Result<CouponDetails>> CreateAsync(CreateCouponRequest request, CancellationToken token)
    {
        RequireTransaction();
        string code = CouponRules.NormalizeCode(request.Code);
        if (code.Length is 0 or > 80 || code.Any(character => !char.IsLetterOrDigit(character) && character is not ('-' or '_')) ||
            !CouponRules.ValidTerms(request.Terms, clock.UtcNow))
            return Result<CouponDetails>.Failure(Invalid);

        var coupon = new Coupon { NormalizedCode = code };
        db.Coupons.Add(coupon);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException error) when (conflicts.Detect(error) == SaveConflict.DuplicateValue)
        {
            return Result<CouponDetails>.Failure(Error.Conflict("كود القسيمة مستخدم بالفعل.", "coupon_code_taken"));
        }

        return await AddVersionAsync(coupon, request.Terms, 1, ActivityActions.CouponCreated, token);
    }

    public async Task<Result<CouponDetails>> UpdateAsync(long id, UpdateCouponRequest request, CancellationToken token)
    {
        var coupon = await LockAsync(id, token);
        if (coupon is null) return Result<CouponDetails>.Failure(Missing);
        var latest = await LatestAsync(id, tracked: false, token);
        if (latest.VersionNo != request.ExpectedVersionNo) return Result<CouponDetails>.Failure(Changed);
        if (!CouponRules.ValidTerms(request.Terms, clock.UtcNow)) return Result<CouponDetails>.Failure(Invalid);
        return await AddVersionAsync(coupon, request.Terms, checked(latest.VersionNo + 1), ActivityActions.CouponUpdated, token);
    }

    public async Task<Result<CouponDetails>> SetPublicationAsync(long id, CouponVersionRequest request, bool publish, CancellationToken token)
    {
        var coupon = await LockAsync(id, token);
        if (coupon is null) return Result<CouponDetails>.Failure(Missing);
        var latest = await LatestAsync(id, tracked: true, token);
        if (latest.VersionNo != request.ExpectedVersionNo) return Result<CouponDetails>.Failure(Changed);
        var now = clock.UtcNow;
        if (publish && (latest.PublishedAtUtc is not null || latest.EndsAtUtc <= now))
            return Result<CouponDetails>.Failure(Error.Conflict("أنشئ إصدارًا صالحًا جديدًا قبل النشر.", "coupon_not_publishable"));
        if (publish && latest.Audience == CouponAudience.Assigned && latest.MaxUsers is int max &&
            await db.CouponRecipients.CountAsync(recipient => recipient.CouponId == id, token) > max)
            return Result<CouponDetails>.Failure(Error.Conflict("حد القسيمة أقل من عدد المستفيدين الحالي.", "coupon_distribution_limit"));
        if (!publish && coupon.Status == CampaignStatus.Disabled) return Result<CouponDetails>.Success(Details(coupon, latest));

        var effective = publish && latest.StartsAtUtc > now ? latest.StartsAtUtc : now;
        var old = await db.CouponVersions.Where(version => version.CouponId == id && version.PublishedAtUtc != null &&
            (version.SupersededAtUtc == null || version.SupersededAtUtc > effective)).ToListAsync(token);
        foreach (var version in old) version.SupersededAtUtc = effective;
        if (publish) latest.PublishedAtUtc = now;
        else await ExpireRestoredAsync(id, now, token);
        coupon.Status = publish ? CampaignStatus.Enabled : CampaignStatus.Disabled;
        Log(publish ? ActivityActions.CouponPublished : ActivityActions.CouponStopped, coupon.Id, latest.VersionNo);
        await db.SaveChangesAsync(token);
        return Result<CouponDetails>.Success(Details(coupon, latest));
    }

    public async Task<Result<CouponDistributionDetails>> DistributeAsync(long id, DistributeCouponRequest request, CancellationToken token)
    {
        var coupon = await LockAsync(id, token);
        if (coupon is null) return Result<CouponDistributionDetails>.Failure(Missing);
        string key = request.RequestKey?.Trim() ?? string.Empty;
        var selected = request.AccountIds?.Order().ToArray() ?? [];
        bool explicitMode = request.SelectionMode == CouponSelectionMode.Explicit;
        int count = explicitMode ? selected.Length : request.Count ?? 0;
        if (key.Length is 0 or > 120 || count <= 0 || !Enum.IsDefined(request.SelectionMode) ||
            (explicitMode && (request.Count is not null || selected.Distinct().Count() != count || selected.Any(value => value <= 0))) ||
            (!explicitMode && selected.Length != 0))
            return Result<CouponDistributionDetails>.Failure(Invalid);

        var prior = await db.CouponDistributions.AsNoTracking().SingleOrDefaultAsync(item => item.CouponId == id && item.RequestKey == key, token);
        if (prior is not null)
        {
            var accountIds = await db.CouponRecipients.AsNoTracking().Where(row => row.DistributionId == prior.Id)
                .OrderBy(row => row.AccountId).Select(row => row.AccountId).ToArrayAsync(token);
            bool matches = prior.SelectionMode == request.SelectionMode && prior.RequestedCount == count &&
                (!explicitMode || accountIds.SequenceEqual(selected)) && await db.CouponVersions.AnyAsync(
                    row => row.Id == prior.CouponVersionId && row.VersionNo == request.ExpectedVersionNo, token);
            return matches ? Result<CouponDistributionDetails>.Success(Distribution(prior, accountIds))
                : Result<CouponDistributionDetails>.Failure(Error.Conflict("تغير طلب التوزيع لهذا المفتاح.", "coupon_distribution_key_reused"));
        }

        var latest = await LatestAsync(id, tracked: false, token);
        if (latest.VersionNo != request.ExpectedVersionNo) return Result<CouponDistributionDetails>.Failure(Changed);
        if (coupon.Status != CampaignStatus.Enabled || latest.PublishedAtUtc is null ||
            latest.EndsAtUtc <= clock.UtcNow || latest.Audience != CouponAudience.Assigned)
            return Result<CouponDistributionDetails>.Failure(Error.Conflict("القسيمة غير متاحة للتوزيع.", "coupon_not_distributable"));

        var assigned = db.CouponRecipients.Where(row => row.CouponId == id);
        int assignedCount = await assigned.CountAsync(token);
        if (latest.MaxUsers is int limit && count > limit - assignedCount)
            return Result<CouponDistributionDetails>.Failure(Error.Conflict("التوزيع يتجاوز حد المستفيدين.", "coupon_distribution_limit"));

        var eligible = db.CustomerAccounts.AsNoTracking()
            .Where(account => account.IsActive && db.Customers.Any(customer => customer.Id == account.CustomerId && customer.IsActive) &&
                !assigned.Any(row => row.AccountId == account.Id));
        if (explicitMode) eligible = eligible.Where(account => selected.Contains(account.Id));
        var accounts = await eligible.Select(account => account.Id).ToArrayAsync(token);
        if (accounts.Length < count)
            return Result<CouponDistributionDetails>.Failure(Error.Conflict(
                $"عدد الحسابات المؤهلة {accounts.Length} والمطلوب {count}.", "coupon_recipients_unavailable"));
        if (!explicitMode) Random.Shared.Shuffle(accounts);
        var winners = accounts.Take(count).Order().ToArray();
        var now = clock.UtcNow;
        var distribution = new CouponDistribution
        {
            CouponId = id, CouponVersionId = latest.Id, CreatedById = actor.UserId!.Value, CreatedAtUtc = now,
            RequestedCount = count, SelectionMode = request.SelectionMode, RequestKey = key,
        };
        db.CouponDistributions.Add(distribution);
        await db.SaveChangesAsync(token);
        db.CouponRecipients.AddRange(winners.Select(account => new CouponRecipient
        {
            CouponId = id, AccountId = account, DistributionId = distribution.Id, AssignedAtUtc = now,
        }));
        Log(ActivityActions.CouponDistributed, id, latest.VersionNo);
        await db.SaveChangesAsync(token);
        return Result<CouponDistributionDetails>.Success(Distribution(distribution, winners));
    }

    public async Task<Result<PagedResult<CouponUseDetails>>> UsageAsync(long id, CouponListQuery query, CancellationToken token)
    {
        if (!await db.Coupons.AnyAsync(coupon => coupon.Id == id, token))
            return Result<PagedResult<CouponUseDetails>>.Failure(Missing);
        var uses = db.BenefitUses.AsNoTracking().Where(use => use.CouponId == id && use.AccountId != null);
        int total = await uses.CountAsync(token);
        var rows = await uses.OrderByDescending(use => use.Id).Skip((query.Page - 1) * query.PageSize).Take(query.PageSize)
            .Select(use => new CouponUseDetails(use.Id, use.AccountId!.Value, use.Document.WebOrderKey, use.Status, use.ReservedUntilUtc))
            .ToListAsync(token);
        return Result<PagedResult<CouponUseDetails>>.Success(new(rows, query.Page, query.PageSize, total));
    }

    private async Task ExpireRestoredAsync(long id, DateTime now, CancellationToken token)
    {
        var rights = await db.BenefitUses.IgnoreQueryFilters()
            .Where(use => use.CouponId == id && use.Status == BenefitStatus.Restored).ToListAsync(token);
        foreach (var use in rights)
        {
            use.Status = BenefitStatus.Expired;
            use.UpdatedAtUtc = now;
            db.BenefitEvents.Add(new BenefitEvent
            {
                Use = use, FromStatus = BenefitStatus.Restored, ToStatus = BenefitStatus.Expired,
                EventKey = "coupon-stop", OccurredAtUtc = now, ActorId = actor.UserId,
            });
        }
    }

    private async Task<Coupon?> LockAsync(long id, CancellationToken token)
    {
        RequireTransaction();
        await locks.AcquireAsync(null, [], [id], [], token);
        return await db.Coupons.SingleOrDefaultAsync(coupon => coupon.Id == id, token);
    }

    private Task<CouponVersion> LatestAsync(long id, bool tracked, CancellationToken token) =>
        (tracked ? db.CouponVersions : db.CouponVersions.AsNoTracking()).Where(row => row.CouponId == id)
            .OrderByDescending(row => row.VersionNo).FirstAsync(token);

    private async Task<Result<CouponDetails>> AddVersionAsync(
        Coupon coupon, CouponTermsInput terms, int number, string action, CancellationToken token)
    {
        var version = new CouponVersion
        {
            CouponId = coupon.Id, VersionNo = number, CreatedById = actor.UserId!.Value, CreatedAtUtc = clock.UtcNow,
            StartsAtUtc = terms.StartsAtUtc, EndsAtUtc = terms.EndsAtUtc, Mode = terms.Mode, Value = terms.Value,
            MaxDiscount = terms.MaxDiscount, MaxUsers = terms.MaxUsers, Audience = terms.Audience,
            AllowOnDiscountedItems = terms.AllowOnDiscountedItems,
        };
        db.CouponVersions.Add(version);
        Log(action, coupon.Id, number);
        await db.SaveChangesAsync(token);
        return Result<CouponDetails>.Success(Details(coupon, version));
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null || actor.UserId is null)
            throw new InvalidOperationException("Coupon administration requires a staff actor and an active transaction.");
    }

    private void Log(string action, long id, int version) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.Coupon, id.ToString(CultureInfo.InvariantCulture))
        {
            NewValues = new { VersionNo = version },
        });

    private static CouponDetails Details(Coupon coupon, CouponVersion version) =>
        new(coupon.Id, coupon.NormalizedCode, coupon.Status, version.Id, version.VersionNo, version.PublishedAtUtc,
            new(version.StartsAtUtc, version.EndsAtUtc, version.Mode, version.Value, version.MaxDiscount, version.MaxUsers,
                version.Audience, version.AllowOnDiscountedItems));

    private static CouponDistributionDetails Distribution(CouponDistribution distribution, int[] accounts) =>
        new(distribution.Id, distribution.CouponId, distribution.CouponVersionId, distribution.SelectionMode, accounts);
}
