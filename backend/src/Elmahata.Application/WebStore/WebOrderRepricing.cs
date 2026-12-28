using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Application.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebOrderRepricing(IAppDbContext db, IClock clock, ShippingQuoteService shipping,
    WebCartPricing pricing, WebOrderBenefits benefits, WebCarts carts)
{
    private static readonly Error Changed = Error.Conflict("معاينة التغيير لم تعد صالحة.", "web_quote_changed");

    private static readonly Error RouteUnavailable = Error.NotFound(
        "المحافظة المطلوبة خارج مسارات التوصيل المتاحة للفرع.", "web_route_unavailable");

    internal async Task<Result<WebCheckoutDetails>> ProposeAsync(WebOrder order, WebOrderAttempt old,
        WebOrderRequoteRequest request, CancellationToken token)
    {
        var previous = await db.WebCheckoutQuotes.AsNoTracking().SingleAsync(row =>
            row.BranchId == order.BranchId && row.Id == old.AcceptedQuoteId, token);
        var snapshot = JsonSerializer.Deserialize<WebCheckoutDetails>(old.Snapshot)!;
        var id = Guid.NewGuid();
        var expires = order.ExpiresAtUtc < clock.UtcNow.AddMinutes(15) ? order.ExpiresAtUtc : clock.UtcNow.AddMinutes(15);
        var address = snapshot.Address;
        if (request.Address is { } change)
        {
            var destination = address with
            {
                GovernorateId = change.GovernorateId, City = change.City.Trim(), Address = change.Address.Trim(),
            };
            if (destination != address) address = destination with { PostalCode = null };
        }

        int company = request.CompanyId ?? old.CompanyId;
        if (address.GovernorateId != old.GovernorateId)
        {
            var routedCompany = await ActiveCompanyAsync(order.BranchId, address.GovernorateId, token);
            if (routedCompany is not int configured || (request.CompanyId is int requested && requested != configured))
                return Result<WebCheckoutDetails>.Failure(RouteUnavailable);
            company = configured;
        }

        var rebuilt = await PriceAsync(order, snapshot with { Address = address }, company,
            request.RemoveCoupon ? null : previous.CouponVersionId, expires, id, token);
        if (rebuilt.IsFailure) return Result<WebCheckoutDetails>.Failure(rebuilt.Error);
        var result = rebuilt.Value;
        if (result.Details.Fingerprint == snapshot.Fingerprint &&
            result.Details.Shipping.CompanyId == snapshot.Shipping.CompanyId &&
            result.Details.Shipping.RateId == snapshot.Shipping.RateId &&
            result.Details.Address == snapshot.Address)
            return Result<WebCheckoutDetails>.Failure(Error.Conflict("السعر والتعريفة لسه زي ما هما.", "web_quote_unchanged"));

        db.WebCheckoutQuotes.Add(new WebCheckoutQuote
        {
            Id = id, BranchId = order.BranchId, OrderId = order.Id, AccountId = order.AccountId, GuestSessionId = order.GuestSessionId,
            CartId = previous.CartId, CartVersion = previous.CartVersion, ExtraListingVariantId = previous.ExtraListingVariantId,
            CouponVersionId = result.CouponVersionId, Snapshot = JsonSerializer.Serialize(result.Details), ExpiresAtUtc = expires,
        });
        return Result<WebCheckoutDetails>.Success(result.Details);
    }

    internal async Task<Result<long>> AcceptAsync(WebOrder order, Guid id, CancellationToken token)
    {
        var quote = await db.WebCheckoutQuotes.SingleOrDefaultAsync(row => row.Id == id && row.BranchId == order.BranchId &&
            row.OrderId == order.Id && row.AccountId == order.AccountId && row.GuestSessionId == order.GuestSessionId, token);
        if (quote is null || quote.AcceptedAtUtc is not null || quote.ExpiresAtUtc <= clock.UtcNow)
            return Result<long>.Failure(Changed);

        var snapshot = JsonSerializer.Deserialize<WebCheckoutDetails>(quote.Snapshot)!;
        var latest = await db.WebOrderAttempts.Where(row => row.BranchId == order.BranchId && row.OrderId == order.Id)
            .OrderByDescending(row => row.AttemptNo).Include(row => row.Lines).FirstAsync(token);
        if (latest.IsCurrent) return Result<long>.Failure(Changed);

        if (snapshot.Address.GovernorateId != latest.GovernorateId &&
            await ActiveCompanyAsync(order.BranchId, snapshot.Address.GovernorateId, token) != snapshot.Shipping.CompanyId)
            return Result<long>.Failure(Changed);

        var rebuilt = await PriceAsync(order, snapshot, snapshot.Shipping.CompanyId, quote.CouponVersionId, quote.ExpiresAtUtc, id, token);
        if (rebuilt.IsFailure || rebuilt.Value.Details.Fingerprint != snapshot.Fingerprint ||
            rebuilt.Value.Details.Shipping.RateId != snapshot.Shipping.RateId)
            return Result<long>.Failure(Changed);

        var key = Guid.NewGuid();
        var reserved = await benefits.ReserveBenefitsAsync(new(new(order.BranchId, order.AccountId), key),
            rebuilt.Value.Request, snapshot.Fingerprint, DateTime.SpecifyKind(order.ExpiresAtUtc, DateTimeKind.Utc), token);
        if (reserved.IsFailure) return Result<long>.Failure(reserved.Error);

        var document = reserved.Value.PriceDocumentId;
        var lines = await db.PriceLines.IgnoreQueryFilters().AsNoTracking().Where(row => row.PriceDocumentId == document)
            .OrderBy(row => row.LineNo).ToArrayAsync(token);
        var earlierIds = latest.Lines.Select(row => row.PriceLineId).ToArray();
        var earlier = await db.PriceLines.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.PriceDocumentId == latest.PriceDocumentId && earlierIds.Contains(row.Id))
            .ToDictionaryAsync(row => row.LineNo, row => row.Id, token);
        var snapshots = latest.Lines.ToDictionary(row => row.PriceLineId);
        if (lines.Length != snapshots.Count || earlier.Count != snapshots.Count) return Result<long>.Failure(Changed);

        var now = clock.UtcNow;
        var attempt = new WebOrderAttempt
        {
            BranchId = order.BranchId, OrderId = order.Id, AttemptNo = latest.AttemptNo + 1, IsCurrent = true,
            WebOrderKey = key, PriceDocumentId = document, AcceptedQuoteId = id, AcceptedAtUtc = now,
            QuoteFingerprint = snapshot.Fingerprint, CompanyId = snapshot.Shipping.CompanyId,
            GovernorateId = snapshot.Shipping.GovernorateId, RateId = snapshot.Shipping.RateId, Snapshot = quote.Snapshot,
        };
        foreach (var line in lines)
        {
            var source = snapshots[earlier[line.LineNo]];
            attempt.Lines.Add(new WebOrderLineSnapshot
            {
                BranchId = order.BranchId, PriceLineId = line.Id, ListingVariantId = source.ListingVariantId,
                ProductName = source.ProductName, VariantLabel = source.VariantLabel,
                Sku = source.Sku, PolicySnapshot = source.PolicySnapshot,
            });
        }

        quote.AcceptedAtUtc = now;
        db.WebOrderAttempts.Add(attempt);
        await db.SaveChangesAsync(token);
        return Result<long>.Success(attempt.Id);
    }

    private Task<int?> ActiveCompanyAsync(int branch, int governorate, CancellationToken token) =>
        db.WebDeliveryRoutes.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.BranchId == branch && row.GovernorateId == governorate && row.IsActive)
            .Select(row => (int?)row.CompanyId).SingleOrDefaultAsync(token);

    private async Task<Result<Priced>> PriceAsync(WebOrder order, WebCheckoutDetails snapshot, int company, long? couponVersion,
        DateTime expires, Guid id, CancellationToken token)
    {
        var route = await shipping.FindAsync(order.BranchId,
            new ShippingRateSelection { CompanyId = company, GovernorateId = snapshot.Address.GovernorateId }, false, token);
        if (route.IsFailure) return Result<Priced>.Failure(route.Error);

        var ids = snapshot.Lines.Select(row => row.ListingVariantId).Distinct().ToArray();
        var options = await carts.OptionsAsync(order.BranchId, ids, token);
        if (ids.Length != options.Count) return Result<Priced>.Failure(Changed);
        var extra = snapshot.Lines.SingleOrDefault(row => row.IsExtra);
        var goods = snapshot.Lines.Where(row => !row.IsExtra).Select(row =>
            new BasketGoodsInput(options[row.ListingVariantId].VariantId, row.Quantity)).ToArray();
        string? code = null;
        if (couponVersion is long version)
        {
            code = await (from terms in db.CouponVersions.AsNoTracking()
                          join coupon in db.Coupons.AsNoTracking() on terms.CouponId equals coupon.Id
                          where terms.Id == version
                          select coupon.NormalizedCode).SingleOrDefaultAsync(token);
            if (code is null) return Result<Priced>.Failure(Changed);
        }

        var request = new WebCartRequest(goods, extra is null ? null : options[extra.ListingVariantId].VariantId, route.Value.Amount, code);
        var priced = await pricing.QuoteCartAsync(new(order.BranchId, order.AccountId), request, token);
        if (priced.IsFailure) return Result<Priced>.Failure(priced.Error);
        if (extra is not null && priced.Value.Lines[^1].Winner.TierId is null) return Result<Priced>.Failure(Changed);

        var rate = route.Value;
        var lines = priced.Value.Lines.Select((line, index) => new WebCheckoutLine(snapshot.Lines[index].ListingVariantId,
            line.Quantity, line.IsExtra, line.Winner.UnitPrice, line.CouponAmount, line.NetAmount)).ToArray();
        var details = snapshot with
        {
            Id = id, ExpiresAtUtc = expires, Lines = lines, GoodsGross = priced.Value.GoodsGross,
            GoodsNet = priced.Value.GoodsNet, Total = priced.Value.Total, Fingerprint = priced.Value.Fingerprint,
            Extras = [], Shipping = new(rate.CompanyId, rate.CompanyName, rate.GovernorateId, rate.GovernorateName, rate.RateId, rate.Amount),
        };
        return Result<Priced>.Success(new(details, request, priced.Value.CouponVersionId));
    }

    private sealed record Priced(WebCheckoutDetails Details, WebCartRequest Request, long? CouponVersionId);
}
