using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Application.Stock;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebCheckout(IAppDbContext db, IClock clock, WebCarts carts, WebStoreConfiguration store,
    WebCartPricing pricing, PromotionQuoteService promotions, WebCatalogListings catalog, IStockRowLock stockLocks)
{
    private static readonly Error Changed = Error.Conflict("السلة أو السعر أو التوصيل اتغير. اطلب معاينة جديدة.", "web_quote_changed");
    private static readonly Error Missing = Error.NotFound("معاينة الطلب غير متاحة.", "web_quote_not_found");
    private static readonly Error InvalidAddress = Error.Validation("راجع بيانات عنوان التوصيل.", "web_checkout_address_invalid");

    public async Task<Result<WebCheckoutDetails>> QuoteAsync(WebStoreAccess owner, WebCheckoutRequest request, CancellationToken token)
    {
        carts.EnsureAccess(owner);
        if ((request.AddressId is null) == (request.Address is null))
        {
            return Result<WebCheckoutDetails>.Failure(InvalidAddress);
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var address = request.AddressId is long saved
            ? await SavedAddressAsync(owner, saved, token)
            : NormalizeAddress(request.Address!);
        if (address is null)
        {
            return Result<WebCheckoutDetails>.Failure(InvalidAddress);
        }

        var id = Guid.NewGuid();
        var expires = clock.UtcNow.AddMinutes(15);
        var result = await BuildAsync(owner, request.CartVersion, address, request.ExtraListingVariantId, request.CouponCode,
            id, expires, token);
        if (result.IsFailure)
        {
            return Result<WebCheckoutDetails>.Failure(result.Error);
        }

        var built = result.Value;
        db.WebCheckoutQuotes.Add(new WebCheckoutQuote
        {
            Id = id, BranchId = owner.BranchId, CartId = built.CartId, CartVersion = request.CartVersion,
            AccountId = Account(owner), GuestSessionId = Account(owner) is null ? owner.PrincipalKey : null,
            SavedAddressId = request.AddressId, ExtraListingVariantId = request.ExtraListingVariantId,
            CouponVersionId = built.CouponVersionId, Snapshot = JsonSerializer.Serialize(built.Details), ExpiresAtUtc = expires,
        });
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<WebCheckoutDetails>.Success(built.Details);
    }

    public async Task<Result<WebCheckoutDetails>> ValidateAsync(WebStoreAccess owner, Guid id, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var result = await PrepareAsync(owner, id, token);
        if (result.IsFailure)
        {
            return Result<WebCheckoutDetails>.Failure(result.Error);
        }

        await transaction.CommitAsync(token);
        return Result<WebCheckoutDetails>.Success(result.Value.Details);
    }

    internal async Task<Result<PreparedQuote>> PrepareAsync(WebStoreAccess owner, Guid id, CancellationToken token,
        bool forSubmission = false)
    {
        carts.EnsureAccess(owner);
        var quote = await db.WebCheckoutQuotes.AsNoTracking()
            .SingleOrDefaultAsync(row => row.BranchId == owner.BranchId && row.Id == id, token);
        if (quote is null || quote.OrderId is not null || !owner.Owns(quote.BranchId, quote.AccountId, quote.GuestSessionId))
        {
            return Result<PreparedQuote>.Failure(Missing);
        }

        if (quote.AcceptedAtUtc is not null || quote.ExpiresAtUtc <= clock.UtcNow)
        {
            return Result<PreparedQuote>.Failure(Changed);
        }

        var snapshot = JsonSerializer.Deserialize<WebCheckoutDetails>(quote.Snapshot)!;
        var address = quote.SavedAddressId is long saved ? await SavedAddressAsync(owner, saved, token) : snapshot.Address;
        if (address != snapshot.Address)
        {
            return Result<PreparedQuote>.Failure(Changed);
        }

        string? code = null;
        if (quote.CouponVersionId is long version)
        {
            code = await (from terms in db.CouponVersions.AsNoTracking()
                          join coupon in db.Coupons.AsNoTracking() on terms.CouponId equals coupon.Id
                          where terms.Id == version
                          select coupon.NormalizedCode).SingleOrDefaultAsync(token);
            if (code is null)
            {
                return Result<PreparedQuote>.Failure(Changed);
            }
        }

        var rebuilt = await BuildAsync(owner, quote.CartVersion, snapshot.Address, quote.ExtraListingVariantId,
            code, id, quote.ExpiresAtUtc, token, forSubmission);
        if (rebuilt.IsFailure || rebuilt.Value.CartId != quote.CartId ||
            rebuilt.Value.Details.Fingerprint != snapshot.Fingerprint ||
            rebuilt.Value.Details.Shipping.RateId != snapshot.Shipping.RateId ||
            rebuilt.Value.Details.Shipping.CompanyId != snapshot.Shipping.CompanyId)
        {
            return Result<PreparedQuote>.Failure(Changed);
        }


        return Result<PreparedQuote>.Success(new(quote, snapshot, rebuilt.Value.Request));
    }

    public async Task<IReadOnlyList<WebAssignedCoupon>> AssignedCouponsAsync(WebStoreAccess owner, CancellationToken token)
    {
        carts.EnsureAccess(owner);
        var account = Account(owner);
        if (account is null)
        {
            return [];
        }

        var now = clock.UtcNow;
        return await (from recipient in db.CouponRecipients.AsNoTracking()
                      join coupon in db.Coupons.AsNoTracking() on recipient.CouponId equals coupon.Id
                      join version in db.CouponVersions.AsNoTracking() on coupon.Id equals version.CouponId
                      where recipient.AccountId == account && coupon.Status == CampaignStatus.Enabled &&
                          version.Audience == CouponAudience.Assigned && version.PublishedAtUtc != null &&
                          version.SupersededAtUtc == null && version.StartsAtUtc <= now && version.EndsAtUtc > now
                      orderby version.EndsAtUtc, coupon.Id
                      select new WebAssignedCoupon(coupon.NormalizedCode, version.StartsAtUtc, version.EndsAtUtc))
            .ToListAsync(token);
    }

    private async Task<Result<BuiltQuote>> BuildAsync(WebStoreAccess owner, byte[] version, WebCheckoutAddress address,
        long? extra, string? code, Guid id, DateTime expires, CancellationToken token, bool forSubmission = false)
    {
        var account = Account(owner);
        if (account is null && !string.IsNullOrWhiteSpace(code))
        {
            return Result<BuiltQuote>.Failure(WebCartPricing.LoginRequired);
        }

        var cart = await carts.Owned(owner).AsNoTracking().SingleOrDefaultAsync(token);
        var goods = cart?.Items.Where(row => !row.IsExtra).OrderBy(row => row.Id).ToArray() ?? [];
        if (cart is null || goods.Length == 0 || !cart.RowVersion.AsSpan().SequenceEqual(version))
        {
            return Result<BuiltQuote>.Failure(Changed);
        }

        var listingIds = goods.Select(row => row.ListingVariantId).ToArray();
        var requiredIds = forSubmission && extra is long selected
            ? listingIds.Append(selected).Distinct().ToArray()
            : listingIds;
        var options = await carts.OptionsAsync(owner.BranchId, requiredIds, token);
        if (options.Count != requiredIds.Length)
        {
            return Result<BuiltQuote>.Failure(Changed);
        }

        var requested = goods.Select(row => new BasketGoodsInput(options[row.ListingVariantId].VariantId, row.Quantity)).ToArray();
        var quantities = requested.GroupBy(row => row.VariantId).ToDictionary(group => group.Key, group => group.Sum(row => row.Quantity));
        if (forSubmission)
        {
            // Take update locks before the serializable availability read can take shared locks.
            await stockLocks.LockAsync(options.Values.Select(option =>
                StockLockTarget.Goods(option.VariantId, owner.BranchId)), token);
        }

        var available = await carts.AvailableAsync(owner.BranchId, options.Values, token);
        if (quantities.Any(row => available.GetValueOrDefault(row.Key) < row.Value))
        {
            return Result<BuiltQuote>.Failure(Changed);
        }

        var shipping = await store.QuoteAsync(address.GovernorateId, token);
        if (shipping.IsFailure)
        {
            return Result<BuiltQuote>.Failure(shipping.Error);
        }

        var subject = new WebOrderSubject(owner.BranchId, account);
        var baseRequest = new WebCartRequest(requested, null, shipping.Value.Amount, null);
        var baseQuote = await pricing.QuoteCartAsync(subject, baseRequest, token);
        if (baseQuote.IsFailure)
        {
            return Result<BuiltQuote>.Failure(baseQuote.Error);
        }

        var context = await pricing.ContextAsync(subject, token);
        if (context.IsFailure)
        {
            return Result<BuiltQuote>.Failure(context.Error);
        }

        // Submission only needs to validate the selected extra. Other candidates are for previews.
        IReadOnlyList<Extra> extras = forSubmission && extra is null
            ? []
            : await ExtrasAsync(context.Value, baseQuote.Value, quantities, token, forSubmission ? extra : null);
        var selection = extra is long key ? extras.SingleOrDefault(item => item.Option.Id == key) : null;
        if (extra is not null && selection is null)
        {
            return Result<BuiltQuote>.Failure(Error.Conflict("العرض الإضافي غير متاح للسلة الحالية.", "web_extra_unavailable"));
        }

        var finalRequest = baseRequest with { CouponCode = code, ExtraVariantId = selection?.Option.VariantId };
        var calculated = extra is null && string.IsNullOrWhiteSpace(code) ? baseQuote
            : await pricing.QuoteCartAsync(subject, finalRequest, token);
        if (calculated.IsFailure)
        {
            return Result<BuiltQuote>.Failure(calculated.Error);
        }

        var priced = calculated.Value;
        var route = shipping.Value;
        var lines = priced.Lines.Select(line => new WebCheckoutLine(
            line.IsExtra ? selection!.Option.Id : goods[line.LineNo - 1].ListingVariantId, line.Quantity,
            line.IsExtra, line.Winner.UnitPrice, line.CouponAmount, line.NetAmount)).ToArray();
        var alternatives = extras.Select(row => new WebCheckoutExtra(row.Option.Id, row.Option.Title, row.Option.Name, row.UnitPrice)).ToArray();
        return Result<BuiltQuote>.Success(new(cart.Id, priced.CouponVersionId,
            new(id, cart.RowVersion, expires, address, new(route.CompanyId, route.CompanyName, route.GovernorateId,
                route.GovernorateName, route.RateId, route.Amount), lines, alternatives, priced.GoodsGross, priced.GoodsNet,
                priced.Total, priced.Fingerprint), finalRequest));
    }

    private async Task<IReadOnlyList<Extra>> ExtrasAsync(PromotionContext context, WebCartQuote quote,
        IReadOnlyDictionary<int, int> quantities, CancellationToken token, long? selectedListingId)
    {
        var goods = quote.Lines.Select(line => new BasketPriceLine(line.VariantId, line.Quantity, line.Winner.UnitPrice)).ToArray();
        var offers = await promotions.BasketOffersAsync(context, null, token, trustedWebOrder: true);
        var variants = offers.Select(offer => PromotionCalculator.SelectTier(offer, context, goods))
            .OfType<BasketTier>().Select(tier => tier.ExtraVariantId).Distinct().ToArray();
        if (variants.Length == 0)
        {
            return [];
        }

        var listingIds = await (from option in db.WebListingVariants.AsNoTracking()
                                join listing in catalog.PublishedListings(context.BranchId) on option.ListingId equals listing.Id
                                where option.BranchId == context.BranchId && option.IsVisible && variants.Contains(option.VariantId)
                                      && (selectedListingId == null || option.Id == selectedListingId)
                                select option.Id).ToArrayAsync(token);
        var options = await carts.OptionsAsync(context.BranchId, listingIds, token);
        var available = await carts.AvailableAsync(context.BranchId, options.Values, token);
        var prices = await pricing.BasketPricesAsync(context, variants, offers, goods, token);
        return options.Values.OrderBy(row => row.Id)
            .Where(option => available.GetValueOrDefault(option.VariantId) > quantities.GetValueOrDefault(option.VariantId)
                && prices.ContainsKey(option.VariantId))
            .Select(option => new Extra(option, prices[option.VariantId])).ToArray();
    }

    private Task<WebCheckoutAddress?> SavedAddressAsync(WebStoreAccess owner, long id, CancellationToken token) =>
        db.WebAddresses.AsNoTracking().Where(row => row.Id == id && row.AccountId == Account(owner) && row.DisabledAtUtc == null)
            .Select(row => new WebCheckoutAddress(row.RecipientName, row.Phone, row.WhatsApp, row.GovernorateId,
                row.City, row.Address, row.PostalCode)).SingleOrDefaultAsync(token);

    private static WebCheckoutAddress? NormalizeAddress(WebCheckoutAddressRequest address) =>
        !EgyptianPhone.TryNormalize(address.Phone, out var phone) || !EgyptianPhone.TryNormalize(address.WhatsApp, out var whatsapp)
            ? null : new(address.RecipientName.Trim(), phone, whatsapp, address.GovernorateId, address.City.Trim(),
                address.Address.Trim(), string.IsNullOrWhiteSpace(address.PostalCode) ? null : address.PostalCode.Trim());

    private static int? Account(WebStoreAccess owner) =>
        owner.PrincipalKind == WebPrincipalKind.Customer ? (int)owner.PrincipalKey : null;

    private sealed record Extra(WebCarts.Option Option, decimal UnitPrice);
    internal sealed record PreparedQuote(WebCheckoutQuote Quote, WebCheckoutDetails Details, WebCartRequest Request);
    private sealed record BuiltQuote(long CartId, long? CouponVersionId, WebCheckoutDetails Details, WebCartRequest Request);
}
