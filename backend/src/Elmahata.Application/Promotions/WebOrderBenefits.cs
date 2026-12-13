using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Promotions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Promotions;

public sealed record WebBenefitKey(WebOrderSubject Subject, Guid OrderKey);
public sealed record WebBenefitHold(long PriceDocumentId, WebBenefitStatus Status, DateTime ExpiresAtUtc, string QuoteFingerprint);

/// <summary>The trusted order service supplies a unique attempt key and commits only successful writes.</summary>
public sealed class WebOrderBenefits(IAppDbContext db, IClock clock, IStockService stock, IStockRowLock stockLocks,
    IPromotionBenefitLock locks, CouponLifecycle coupons, WebCartPricing pricing, ISaveConflictDetector conflicts)
{
    private static readonly Error Changed = Error.Conflict("تغير سعر الطلب. أعد معاينة السلة.", "web_quote_changed");
    private static readonly Error InvalidState = Error.Conflict("حالة حجز الطلب لا تسمح بالإجراء.", "web_hold_conflict");
    private static readonly Error Missing = Error.NotFound("حجز الطلب غير موجود.", "web_hold_missing");

    public async Task<Result<WebBenefitHold>> ReserveBenefitsAsync(WebBenefitKey key, WebCartRequest cart,
        string expectedFingerprint, DateTime expiresAtUtc, CancellationToken token)
    {
        RequireTransaction();
        if (key.OrderKey == Guid.Empty || expiresAtUtc.Kind != DateTimeKind.Utc)
            return Result<WebBenefitHold>.Failure(WebCartPricing.Invalid);
        var prior = await Reservations(key).AsNoTracking().SingleOrDefaultAsync(token);
        if (prior is not null) return Replay(prior, expectedFingerprint, expiresAtUtc);
        if (expiresAtUtc <= clock.UtcNow) return Result<WebBenefitHold>.Failure(InvalidState);

        var first = await pricing.QuoteCartAsync(key.Subject, cart, token);
        if (first.IsFailure || first.Value.Fingerprint != expectedFingerprint)
        {
            // The same attempt may have committed while the quote was being read.
            prior = await Reservations(key).AsNoTracking().SingleOrDefaultAsync(token);
            return prior is null
                ? Result<WebBenefitHold>.Failure(first.IsFailure ? first.Error : Changed)
                : Replay(prior, expectedFingerprint, expiresAtUtc);
        }

        var goods = first.Value.Lines.Select(line => new StockLine(line.VariantId, line.Quantity)).ToArray();
        await LockStockAsync(key.Subject.BranchId, goods, token);
        prior = await Reservations(key).AsNoTracking().SingleOrDefaultAsync(token);
        if (prior is not null) return Replay(prior, expectedFingerprint, expiresAtUtc);
        var held = await stock.ReserveAsync(new StockReserveRequest(key.Subject.BranchId, goods), token);
        if (held.IsFailure) return Result<WebBenefitHold>.Failure(held.Error);

        // Existing drafts are included so publication cannot add an unlocked candidate.
        long[] campaignIds = await db.Promotions.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.Channel == PromotionChannel.Web && (row.BranchId == null || row.BranchId == key.Subject.BranchId))
            .Select(row => row.Id).ToArrayAsync(token);
        await locks.AcquireAsync(key.Subject.BranchId, campaignIds, [], [], token);
        var context = await pricing.ContextAsync(key.Subject, token);
        if (context.IsFailure) return Result<WebBenefitHold>.Failure(context.Error);
        var priced = await pricing.QuoteAsync(context.Value, key.Subject.AccountId, cart, token);
        if (priced.IsFailure) return Result<WebBenefitHold>.Failure(priced.Error);
        var quote = priced.Value;
        if (quote.Fingerprint != expectedFingerprint ||
            quote.Lines.Any(line => line.Winner.PromotionId is long id && !campaignIds.Contains(id)))
            return Result<WebBenefitHold>.Failure(Changed);
        var now = context.Value.PricedAt.UtcDateTime;
        if (expiresAtUtc <= now) return Result<WebBenefitHold>.Failure(InvalidState);

        var reservation = new WebBenefitReservation
        {
            Document = new PriceDocument
            {
                BranchId = key.Subject.BranchId, AccountId = key.Subject.AccountId, CustomerId = context.Value.CustomerId,
                Channel = PromotionChannel.Web, WebOrderKey = key.OrderKey, QuoteFingerprint = quote.Fingerprint, PricedAtUtc = now,
                GoodsGross = quote.GoodsGross, GoodsNet = quote.GoodsNet, DeliveryFee = quote.DeliveryFee, Total = quote.Total,
            },
            ExpiresAtUtc = expiresAtUtc, Status = WebBenefitStatus.Pending,
        };
        db.WebBenefitReservations.Add(reservation);
        var lines = quote.Lines.Select(line => new PriceLine
        {
            Document = reservation.Document, LineNo = line.LineNo, VariantId = line.VariantId, Quantity = line.Quantity,
            IsBasketExtra = line.IsExtra, BaseUnitPrice = line.BaseUnitPrice, ChargedUnitPrice = line.Winner.UnitPrice,
            MinUnitPriceSnapshot = line.MinimumUnitPrice, NetAmount = line.NetAmount,
        }).ToArray();
        db.PriceLines.AddRange(lines);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException error) when (conflicts.Detect(error) == SaveConflict.DuplicateValue)
        {
            return Result<WebBenefitHold>.Failure(InvalidState);
        }

        var discountLines = quote.Lines.Where(line => line.Winner.VersionId.HasValue).ToArray();
        var versionIds = discountLines.Select(line => line.Winner.VersionId!.Value).Distinct().ToArray();
        if (versionIds.Length > 0)
        {
            var versions = await db.PromotionVersions.IgnoreQueryFilters().AsNoTracking().Where(row => versionIds.Contains(row.Id))
                .ToDictionaryAsync(row => row.Id, token);
            var uses = new Dictionary<long, BenefitUse>();
            foreach (var version in versions.Values.Where(row => row.CustomerLimit != null).DistinctBy(row => row.PromotionId))
            {
                var use = new BenefitUse
                {
                    PriceDocumentId = reservation.PriceDocumentId, AccountId = key.Subject.AccountId,
                    CustomerId = context.Value.CustomerId!.Value, PromotionId = version.PromotionId,
                    Status = BenefitStatus.Reserved, ReservedUntilUtc = expiresAtUtc, CreatedAtUtc = now, UpdatedAtUtc = now,
                };
                uses.Add(version.PromotionId, use);
                db.BenefitEvents.Add(new BenefitEvent { Use = use, EventKey = "web-reserve", ToStatus = use.Status, OccurredAtUtc = now });
            }
            if (uses.Count > 0) await db.SaveChangesAsync(token);
            foreach (var line in discountLines)
            {
                var version = versions[line.Winner.VersionId!.Value];
                db.DiscountAllocations.Add(new DiscountAllocation
                {
                    PriceLineId = lines[line.LineNo - 1].Id, PromotionVersionId = version.Id, TierId = line.Winner.TierId,
                    BenefitUseId = uses.GetValueOrDefault(version.PromotionId)?.Id,
                    Source = line.Winner.TierId.HasValue ? PriceDiscountSource.BasketExtra : PriceDiscountSource.ProductOffer,
                    Amount = (line.BaseUnitPrice - line.Winner.UnitPrice) * line.Quantity, TitleSnapshot = version.Name,
                });
            }
        }

        if (quote.CouponVersionId is long couponVersion)
        {
            var reserved = await coupons.ReserveAsync(new(reservation.PriceDocumentId, key.Subject.AccountId!.Value,
                key.OrderKey, couponVersion, expiresAtUtc), token);
            if (reserved.IsFailure) return Result<WebBenefitHold>.Failure(reserved.Error);
        }
        await db.SaveChangesAsync(token);
        return Result<WebBenefitHold>.Success(Hold(reservation));
    }

    /// <summary>Confirms benefits. The confirmed order retains its stock hold for fulfillment by the order service.</summary>
    public async Task<Result<WebBenefitHold>> ConfirmBenefitsAsync(WebBenefitKey key, CancellationToken token)
    {
        var locked = await LockAsync(key, withStock: false, token);
        if (locked.IsFailure) return Result<WebBenefitHold>.Failure(locked.Error);
        var (reservation, uses, _) = locked.Value;
        if (reservation.Status == WebBenefitStatus.Confirmed) return Result<WebBenefitHold>.Success(Hold(reservation));
        var now = clock.UtcNow;
        if (reservation.Status != WebBenefitStatus.Pending || reservation.ExpiresAtUtc <= now)
            return Result<WebBenefitHold>.Failure(InvalidState);

        var coupon = uses.SingleOrDefault(row => row.CouponId != null);
        if (coupon is not null)
        {
            var result = await coupons.ConfirmAsync(CouponKey(key, coupon), token);
            if (result.IsFailure) return Result<WebBenefitHold>.Failure(result.Error);
        }
        foreach (var use in uses.Where(row => row.PromotionId != null)) Move(use, BenefitStatus.Consumed, "web-confirm", now);
        reservation.Status = WebBenefitStatus.Confirmed;
        reservation.ConfirmedAtUtc = now;
        await db.SaveChangesAsync(token);
        return Result<WebBenefitHold>.Success(Hold(reservation));
    }

    public async Task<Result<WebBenefitHold>> ReleaseBenefitsAsync(WebBenefitKey key, CancellationToken token)
    {
        var locked = await LockAsync(key, withStock: true, token);
        if (locked.IsFailure) return Result<WebBenefitHold>.Failure(locked.Error);
        var (reservation, uses, goods) = locked.Value;
        if (reservation.Status is WebBenefitStatus.Released or WebBenefitStatus.Expired)
            return Result<WebBenefitHold>.Success(Hold(reservation));
        if (reservation.Status != WebBenefitStatus.Pending) return Result<WebBenefitHold>.Failure(InvalidState);

        var released = await stock.ReleaseAsync(new StockReserveRequest(key.Subject.BranchId, goods), token);
        if (released.IsFailure) return Result<WebBenefitHold>.Failure(released.Error);
        var coupon = uses.SingleOrDefault(row => row.CouponId != null);
        if (coupon is not null)
        {
            var result = await coupons.ReleaseAsync(CouponKey(key, coupon), token);
            if (result.IsFailure) return Result<WebBenefitHold>.Failure(result.Error);
        }
        var now = clock.UtcNow;
        bool expired = reservation.ExpiresAtUtc <= now;
        foreach (var use in uses.Where(row => row.PromotionId != null))
            Move(use, expired ? BenefitStatus.Expired : BenefitStatus.Released, "web-release", now);
        reservation.Status = expired ? WebBenefitStatus.Expired : WebBenefitStatus.Released;
        await db.SaveChangesAsync(token);
        return Result<WebBenefitHold>.Success(Hold(reservation));
    }

    /// <summary>Records benefit corrections for a confirmed order. The order service handles physical stock and refunds.</summary>
    public async Task<Result> RecordOrderCorrectionAsync(WebBenefitKey key, CouponCorrection correction, CancellationToken token)
    {
        if (string.IsNullOrWhiteSpace(correction.EventKey) || correction.EventKey.Length > 100 ||
            (correction.Cancelled && correction.HasReplacement)) return Result.Failure(WebCartPricing.Invalid);
        var locked = await LockAsync(key, withStock: false, token);
        if (locked.IsFailure) return Result.Failure(locked.Error);
        var (reservation, uses, _) = locked.Value;
        if (reservation.Status != WebBenefitStatus.Confirmed) return Result.Failure(InvalidState);
        var previous = db.WebPriceReturns.IgnoreQueryFilters().Where(row => row.Line.PriceDocumentId == reservation.PriceDocumentId);
        if (await previous.AnyAsync(row => row.EventKey == correction.EventKey, token)) return Result.Success();
        var ordered = await db.PriceLines.IgnoreQueryFilters().AsNoTracking().Where(row => row.PriceDocumentId == reservation.PriceDocumentId)
            .OrderBy(row => row.LineNo).ToListAsync(token);
        var quantityByLine = ordered.ToDictionary(row => row.LineNo, row => row.Quantity);
        var earlier = await previous.GroupBy(row => row.PriceLineId)
            .Select(group => new { Id = group.Key, Quantity = group.Sum(row => row.Quantity) })
            .ToDictionaryAsync(row => row.Id, row => row.Quantity, token);
        var supplied = correction.CumulativeReturnedByLine;
        if (ordered.Count == 0 || (!correction.Cancelled && (supplied is null ||
            supplied.Any(item => !quantityByLine.TryGetValue(item.Key, out int quantity) || item.Value < 0 || item.Value > quantity))))
            return Result.Failure(WebCartPricing.Invalid);

        var returned = ordered.ToDictionary(row => row.LineNo,
            row => correction.Cancelled ? row.Quantity : supplied!.GetValueOrDefault(row.LineNo, earlier.GetValueOrDefault(row.Id)));
        if (ordered.Any(row => returned[row.LineNo] < earlier.GetValueOrDefault(row.Id)))
            return Result.Failure(WebCartPricing.Invalid);
        correction = correction with { CumulativeReturnedByLine = returned };
        var eventTime = clock.UtcNow;
        var changes = ordered.Select(row => new WebPriceReturn
        {
            PriceLineId = row.Id, EventKey = correction.EventKey,
            Quantity = returned[row.LineNo] - earlier.GetValueOrDefault(row.Id), OccurredAtUtc = eventTime,
        }).Where(row => row.Quantity > 0).ToList();
        if (changes.Count == 0) changes.Add(new WebPriceReturn
        {
            PriceLineId = ordered[0].Id, EventKey = correction.EventKey, OccurredAtUtc = eventTime,
        });
        db.WebPriceReturns.AddRange(changes);

        var coupon = uses.SingleOrDefault(row => row.CouponId != null);
        if (coupon is not null)
        {
            var result = await coupons.CorrectAsync(CouponKey(key, coupon), correction, token);
            if (result.IsFailure) return result;
        }
        if (!correction.HasReplacement)
        {
            var promotionUses = uses.Where(row => row.PromotionId != null && row.Status == BenefitStatus.Consumed).ToArray();
            var ids = promotionUses.Select(row => row.Id).ToArray();
            var affected = (await db.DiscountAllocations.IgnoreQueryFilters().AsNoTracking()
                .Where(row => row.BenefitUseId.HasValue && ids.Contains(row.BenefitUseId.Value))
                .Select(row => new { UseId = row.BenefitUseId!.Value, row.Line.LineNo, row.Line.Quantity })
                .ToListAsync(token)).ToLookup(row => row.UseId);
            var now = clock.UtcNow;
            foreach (var use in promotionUses)
            {
                var lines = affected[use.Id];
                if (correction.Cancelled || (lines.Any() && lines.All(line => returned!.GetValueOrDefault(line.LineNo) == line.Quantity)))
                    Move(use, BenefitStatus.Released, $"correction:{correction.EventKey}", now, correction.EventKey);
            }
        }
        await db.SaveChangesAsync(token);
        return Result.Success();
    }

    private async Task<Result<(WebBenefitReservation Reservation, BenefitUse[] Uses, StockLine[] Goods)>> LockAsync(
        WebBenefitKey key, bool withStock, CancellationToken token)
    {
        RequireTransaction();
        var found = await Reservations(key).AsNoTracking().Select(row => (long?)row.PriceDocumentId).SingleOrDefaultAsync(token);
        if (found is not long id) return Result<(WebBenefitReservation, BenefitUse[], StockLine[])>.Failure(Missing);
        var goods = withStock ? await db.PriceLines.IgnoreQueryFilters().AsNoTracking().Where(row => row.PriceDocumentId == id)
            .OrderBy(row => row.LineNo).Select(row => new StockLine(row.VariantId, row.Quantity, null)).ToArrayAsync(token) : [];
        if (withStock) await LockStockAsync(key.Subject.BranchId, goods, token);
        await locks.AcquireWebDocumentAsync(id, key.Subject.BranchId, token);
        var reservation = await Reservations(key).SingleAsync(token);
        var uses = await db.BenefitUses.IgnoreQueryFilters().Where(row => row.PriceDocumentId == id).ToArrayAsync(token);
        await locks.AcquireAsync(key.Subject.BranchId, uses.Select(row => row.PromotionId).OfType<long>(),
            uses.Select(row => row.CouponId).OfType<long>(), uses.Select(row => row.Id), token);
        return Result<(WebBenefitReservation, BenefitUse[], StockLine[])>.Success((reservation, uses, goods));
    }

    private IQueryable<WebBenefitReservation> Reservations(WebBenefitKey key) =>
        db.WebBenefitReservations.IgnoreQueryFilters().Include(row => row.Document)
            .Where(row => row.Document.WebOrderKey == key.OrderKey && row.Document.Channel == PromotionChannel.Web &&
                row.Document.BranchId == key.Subject.BranchId && row.Document.AccountId == key.Subject.AccountId);

    private Task LockStockAsync(int branch, IEnumerable<StockLine> goods, CancellationToken token) =>
        stockLocks.LockAsync(goods.Select(line => StockLockTarget.Goods(line.VariantId, branch)), token);

    private static CouponHoldKey CouponKey(WebBenefitKey key, BenefitUse use) => new(use.Id, use.AccountId!.Value, key.OrderKey);

    private static WebBenefitHold Hold(WebBenefitReservation reservation) =>
        new(reservation.PriceDocumentId, reservation.Status, reservation.ExpiresAtUtc, reservation.Document.QuoteFingerprint);

    private static Result<WebBenefitHold> Replay(WebBenefitReservation reservation, string fingerprint, DateTime expiresAtUtc) =>
        reservation.Document.QuoteFingerprint == fingerprint && reservation.ExpiresAtUtc == expiresAtUtc
            ? Result<WebBenefitHold>.Success(Hold(reservation))
            : Result<WebBenefitHold>.Failure(InvalidState);

    private void Move(BenefitUse use, BenefitStatus status, string key, DateTime now, string? correction = null)
    {
        db.BenefitEvents.Add(new BenefitEvent
        {
            Use = use, EventKey = key, FromStatus = use.Status, ToStatus = status, OccurredAtUtc = now, CorrectionKey = correction,
        });
        use.Status = status;
        use.UpdatedAtUtc = now;
    }

    private void RequireTransaction()
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Web order changes require a transaction.");
    }
}
