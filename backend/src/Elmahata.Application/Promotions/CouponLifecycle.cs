using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Promotions;

/// <summary>Internal web order operations. The trusted order workflow supplies identity and commits only a successful operation.</summary>
public sealed class CouponLifecycle(IAppDbContext db, IClock clock, IPromotionBenefitLock locks)
{
    private static readonly Error Unavailable = Error.Conflict("القسيمة غير متاحة لهذا الطلب.", "coupon_unavailable");
    private static readonly Error InvalidOrder = Error.Validation("بيانات استخدام القسيمة غير صالحة.", "coupon_order_invalid");
    private static readonly Error Stale = Error.Conflict("تغيرت معاينة القسيمة. أعد التسعير.", "coupon_quote_changed");
    private static readonly Error HoldConflict = Error.Conflict("حجز القسيمة غير قابل لهذا الإجراء.", "coupon_hold_conflict");

    public Task<Result<CouponQuote>> QuoteAsync(string code, int accountId, IEnumerable<SalePriceLine> merchandise, CancellationToken token) =>
        QuoteAsync(code, accountId, merchandise, clock.UtcNow, token);

    internal async Task<Result<CouponQuote>> QuoteAsync(string code, int accountId, IEnumerable<SalePriceLine> merchandise,
        DateTime pricedAtUtc, CancellationToken token)
    {
        string normalized = CouponRules.NormalizeCode(code);
        var coupon = await db.Coupons.AsNoTracking().SingleOrDefaultAsync(row => row.NormalizedCode == normalized, token);
        if (coupon is null) return Result<CouponQuote>.Failure(Unavailable);
        var eligible = await EligibleAsync(coupon, accountId, pricedAtUtc, token);
        if (eligible is null) return Result<CouponQuote>.Failure(Unavailable);
        try
        {
            var result = Calculate(eligible.Version, merchandise);
            return Result<CouponQuote>.Success(new(coupon.Id, eligible.Version.Id, result));
        }
        catch (ArgumentException)
        {
            return Result<CouponQuote>.Failure(InvalidOrder);
        }
    }

    public async Task<Result<CouponHoldKey>> ReserveAsync(ReserveCouponRequest request, CancellationToken token)
    {
        RequireTransaction();
        var expected = await db.CouponVersions.AsNoTracking().SingleOrDefaultAsync(row => row.Id == request.ExpectedVersionId, token);
        var document = await db.PriceDocuments.IgnoreQueryFilters().AsNoTracking().SingleOrDefaultAsync(row =>
            row.Id == request.PriceDocumentId && row.Channel == PromotionChannel.Web &&
            row.WebOrderKey == request.OrderKey && row.AccountId == request.AccountId && row.CustomerId != null, token);
        if (expected is null || document is null) return Result<CouponHoldKey>.Failure(InvalidOrder);

        await locks.AcquireWebDocumentAsync(document.Id, document.BranchId, token);
        await locks.AcquireAsync(document.BranchId, [], [expected.CouponId], [], token);
        var prior = await Uses(expected.CouponId).SingleOrDefaultAsync(row => row.PriceDocumentId == document.Id, token);
        if (prior is not null)
        {
            return prior.AccountId == request.AccountId && prior.ReservedUntilUtc == request.ReservedUntilUtc &&
                (prior.Status == BenefitStatus.Consumed || (prior.Status == BenefitStatus.Reserved && prior.ReservedUntilUtc > clock.UtcNow))
                ? Result<CouponHoldKey>.Success(new(prior.Id, request.AccountId, request.OrderKey))
                : Result<CouponHoldKey>.Failure(HoldConflict);
        }
        if (await db.BenefitUses.IgnoreQueryFilters().AnyAsync(
            row => row.PriceDocumentId == document.Id && row.CouponId != null, token))
            return Result<CouponHoldKey>.Failure(HoldConflict);

        var now = clock.UtcNow;
        if (request.ReservedUntilUtc.Kind != DateTimeKind.Utc || request.ReservedUntilUtc <= now)
            return Result<CouponHoldKey>.Failure(InvalidOrder);
        var coupon = await db.Coupons.AsNoTracking().SingleAsync(row => row.Id == expected.CouponId, token);
        var eligible = await EligibleAsync(coupon, request.AccountId, now, token);
        if (eligible is null) return Result<CouponHoldKey>.Failure(Unavailable);
        if (eligible.Version.Id != expected.Id || eligible.CustomerId != document.CustomerId)
            return Result<CouponHoldKey>.Failure(Stale);

        var lines = await db.PriceLines.IgnoreQueryFilters().AsNoTracking().Where(line => line.PriceDocumentId == document.Id)
            .OrderBy(line => line.LineNo).ToListAsync(token);
        CouponPricing pricing;
        try
        {
            pricing = Calculate(eligible.Version, lines.Select(line =>
                new SalePriceLine(line.LineNo, line.Quantity, line.BaseUnitPrice, line.ChargedUnitPrice, line.MinUnitPriceSnapshot)));
        }
        catch (ArgumentException)
        {
            return Result<CouponHoldKey>.Failure(InvalidOrder);
        }
        var allocated = pricing.Lines.ToDictionary(line => line.LineNo, line => line.Amount);
        if (pricing.Status != CouponPriceStatus.Applied ||
            lines.Any(line => line.NetAmount != line.Quantity * line.ChargedUnitPrice - allocated.GetValueOrDefault(line.LineNo)) ||
            lines.Sum(line => line.NetAmount) != document.GoodsNet ||
            lines.Sum(line => line.BaseUnitPrice * line.Quantity) != document.GoodsGross)
            return Result<CouponHoldKey>.Failure(Stale);

        var use = new BenefitUse
        {
            PriceDocumentId = document.Id, CouponId = coupon.Id, AccountId = request.AccountId, CustomerId = eligible.CustomerId,
            Status = BenefitStatus.Reserved, ReservedUntilUtc = request.ReservedUntilUtc,
            CreatedAtUtc = now, UpdatedAtUtc = now, ReusedFromId = eligible.ReusableUseId,
        };
        if (eligible.ReusableUseId is long previousId)
        {
            var reusable = await Uses(coupon.Id).Include(row => row.Document).SingleAsync(row => row.Id == previousId, token);
            await locks.AcquireAsync(reusable.Document.BranchId, [], [], [reusable.Id], token);
            Move(reusable, BenefitStatus.Released, $"reused-{document.Id}", now);
        }

        db.BenefitUses.Add(use);
        AddEvent(use, null, "reserve", now);
        await db.SaveChangesAsync(token);
        var byLine = lines.ToDictionary(line => line.LineNo);
        db.DiscountAllocations.AddRange(pricing.Lines.Select(discount => new DiscountAllocation
        {
            PriceLineId = byLine[discount.LineNo].Id, Source = PriceDiscountSource.Coupon, Amount = discount.Amount,
            TitleSnapshot = "قسيمة شراء", CouponVersionId = expected.Id, BenefitUseId = use.Id,
        }));
        await db.SaveChangesAsync(token);
        return Result<CouponHoldKey>.Success(new(use.Id, request.AccountId, request.OrderKey));
    }

    public async Task<Result> ConfirmAsync(CouponHoldKey key, CancellationToken token)
    {
        var use = await LockUseAsync(key, token);
        if (use is null) return Result.Failure(InvalidOrder);
        if (use.Status == BenefitStatus.Consumed) return Result.Success();
        var now = clock.UtcNow;
        if (use.Status != BenefitStatus.Reserved || use.ReservedUntilUtc <= now) return Result.Failure(HoldConflict);
        Move(use, BenefitStatus.Consumed, "confirm", now);
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    public async Task<Result> ReleaseAsync(CouponHoldKey key, CancellationToken token)
    {
        var use = await LockUseAsync(key, token);
        if (use is null) return Result.Failure(InvalidOrder);
        if (use.Status is BenefitStatus.Released or BenefitStatus.Restored or BenefitStatus.Expired) return Result.Success();
        if (use.Status != BenefitStatus.Reserved) return Result.Failure(HoldConflict);
        var now = clock.UtcNow;
        var since = await CurrentWindowAsync(use.CouponId!.Value, now, token);
        var next = use.ReusedFromId != null && since is DateTime start && use.CreatedAtUtc >= start
            ? BenefitStatus.Restored
            : use.ReservedUntilUtc <= now ? BenefitStatus.Expired : BenefitStatus.Released;
        Move(use, next, "release", now);
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    public async Task<Result> CorrectAsync(CouponHoldKey key, CouponCorrection correction, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(correction.EventKey) || correction.EventKey.Length > 100 ||
            (correction.Cancelled && correction.HasReplacement))
            return Result.Failure(InvalidOrder);
        var use = await LockUseAsync(key, token);
        if (use is null) return Result.Failure(InvalidOrder);
        string eventKey = $"correction:{correction.EventKey}";
        if (await db.BenefitEvents.IgnoreQueryFilters().AnyAsync(row => row.BenefitUseId == use.Id && row.EventKey == eventKey, token))
            return Result.Success();
        if (use.Status is BenefitStatus.Restored or BenefitStatus.Expired or BenefitStatus.Released) return Result.Success();
        if (use.Status != BenefitStatus.Consumed) return Result.Failure(HoldConflict);

        bool full = correction.Cancelled;
        if (!correction.Cancelled)
        {
            var expected = await db.PriceLines.IgnoreQueryFilters().AsNoTracking().Where(row => row.PriceDocumentId == use.PriceDocumentId)
                .ToDictionaryAsync(row => row.LineNo, row => row.Quantity, token);
            var returned = correction.CumulativeReturnedByLine;
            if (returned is null || returned.Any(item => !expected.TryGetValue(item.Key, out int quantity) || item.Value < 0 || item.Value > quantity))
                return Result.Failure(InvalidOrder);
            full = !correction.HasReplacement && expected.Count > 0 && expected.All(line => returned.GetValueOrDefault(line.Key) == line.Value);
        }

        var now = clock.UtcNow;
        var next = BenefitStatus.Consumed;
        if (full)
        {
            var since = await CurrentWindowAsync(use.CouponId!.Value, now, token);
            next = since is DateTime start && use.CreatedAtUtc >= start ? BenefitStatus.Restored : BenefitStatus.Expired;
        }
        Move(use, next, eventKey, now, correction.EventKey);
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    private async Task<Eligibility?> EligibleAsync(Coupon coupon, int accountId, DateTime now, CancellationToken token)
    {
        if (coupon.Status != CampaignStatus.Enabled) return null;
        var versions = db.CouponVersions.AsNoTracking();
        var version = await versions.Effective(coupon.Id, now).SingleOrDefaultAsync(token);
        if (version is null) return null;

        int? customer = await db.CustomerAccounts.AsNoTracking().Where(row => row.Id == accountId && row.IsActive &&
            db.Customers.Any(customer => customer.Id == row.CustomerId && customer.IsActive))
            .Select(row => (int?)row.CustomerId).SingleOrDefaultAsync(token);
        if (customer is null || (version.Audience == CouponAudience.Assigned &&
            !await db.CouponRecipients.AsNoTracking().AnyAsync(row => row.CouponId == coupon.Id && row.AccountId == accountId, token)))
            return null;

        var start = CouponRules.ActiveSince(await versions.Where(row => row.CouponId == coupon.Id && row.PublishedAtUtc != null)
            .ToListAsync(token), now);
        var all = Uses(coupon.Id).AsNoTracking();
        var own = all.Where(row => row.AccountId == accountId);
        if (await own.AnyAsync(row => row.Status == BenefitStatus.Consumed ||
            (row.Status == BenefitStatus.Reserved && row.ReservedUntilUtc > now), token)) return null;
        long? reusable = await own.Where(row => (row.Status == BenefitStatus.Restored && row.UpdatedAtUtc >= start) ||
            (row.Status == BenefitStatus.Reserved && row.ReusedFromId != null &&
                row.ReservedUntilUtc <= now && row.CreatedAtUtc >= start)).OrderByDescending(row => row.Id)
            .Select(row => (long?)row.Id).FirstOrDefaultAsync(token);
        if (reusable is null && version.MaxUsers is int limit)
        {
            int taken = await all.Where(row => row.Status == BenefitStatus.Consumed ||
                (row.Status == BenefitStatus.Restored && row.UpdatedAtUtc >= start) ||
                (row.Status == BenefitStatus.Reserved && (row.ReservedUntilUtc > now ||
                    (row.ReusedFromId != null && row.CreatedAtUtc >= start))))
                .Select(row => row.AccountId).Distinct().CountAsync(token);
            if (taken >= limit) return null;
        }
        return new(version, customer.Value, reusable);
    }

    private async Task<DateTime?> CurrentWindowAsync(long couponId, DateTime now, CancellationToken token)
    {
        if (!await db.Coupons.AnyAsync(row => row.Id == couponId && row.Status == CampaignStatus.Enabled, token) ||
            !await db.CouponVersions.Effective(couponId, now).AnyAsync(token)) return null;
        var versions = await db.CouponVersions.AsNoTracking().Where(row => row.CouponId == couponId && row.PublishedAtUtc != null)
            .ToListAsync(token);
        return CouponRules.ActiveSince(versions, now);
    }

    private async Task<BenefitUse?> LockUseAsync(CouponHoldKey key, CancellationToken token)
    {
        RequireTransaction();
        var query = db.BenefitUses.IgnoreQueryFilters().Where(row => row.Id == key.UseId && row.CouponId != null &&
            row.AccountId == key.AccountId && row.Document.Channel == PromotionChannel.Web && row.Document.WebOrderKey == key.OrderKey);
        var reference = await query.AsNoTracking().Select(row => new { CouponId = row.CouponId!.Value, row.Document.BranchId })
            .SingleOrDefaultAsync(token);
        if (reference is null) return null;
        await locks.AcquireAsync(reference.BranchId, [], [reference.CouponId], [key.UseId], token);
        return await query.SingleOrDefaultAsync(token);
    }

    private void Move(BenefitUse use, BenefitStatus next, string key, DateTime now, string? correction = null)
    {
        var previous = use.Status;
        use.Status = next;
        use.UpdatedAtUtc = now;
        AddEvent(use, previous, key, now, correction);
    }

    private void AddEvent(BenefitUse use, BenefitStatus? previous, string key, DateTime now, string? correction = null) =>
        db.BenefitEvents.Add(new BenefitEvent
        {
            Use = use, FromStatus = previous, ToStatus = use.Status, EventKey = key, OccurredAtUtc = now, CorrectionKey = correction,
        });

    private IQueryable<BenefitUse> Uses(long couponId) => db.BenefitUses.IgnoreQueryFilters().Where(row => row.CouponId == couponId);

    private static CouponPricing Calculate(CouponVersion version, IEnumerable<SalePriceLine> merchandise) =>
        CouponCalculator.Calculate(new(version.Mode, version.Value, version.MaxDiscount, version.AllowOnDiscountedItems), merchandise);

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Coupon usage requires an active order transaction.");
    }

    private sealed record Eligibility(CouponVersion Version, int CustomerId, long? ReusableUseId);
}
