using System.Globalization;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Promotions;

/// <summary>Identity and branch resolved by the trusted web order application.</summary>
public sealed record WebOrderSubject(int BranchId, int? AccountId);
public sealed record WebCartRequest(IReadOnlyList<BasketGoodsInput> Goods, int? ExtraVariantId, decimal DeliveryFee, string? CouponCode);
public sealed record WebCartLine(int LineNo, int VariantId, int Quantity, bool IsExtra, decimal BaseUnitPrice,
    decimal MinimumUnitPrice, PromotionPrice Winner, decimal CouponAmount, decimal NetAmount);
public sealed record WebCartQuote(IReadOnlyList<WebCartLine> Lines, decimal GoodsGross, decimal GoodsNet, decimal DeliveryFee,
    decimal Total, long? CouponVersionId, string Fingerprint);

public sealed class WebCartPricing(
    IAppDbContext db, IClock clock, IFileHasher hasher, CampaignCatalog catalog, PromotionQuoteService promotions, CouponLifecycle coupons)
{
    internal static readonly Error Invalid = Error.Validation("راجع بيانات السلة والطلب.", "web_cart_invalid");
    internal static readonly Error LoginRequired = Error.Unauthorized("سجل الدخول لاستخدام القسيمة أو متابعة هذا الحساب.", "web_login_required");

    internal async Task<Dictionary<int, CatalogDisplayPrice>> CatalogPricesAsync(int branchId, int[] ids, CancellationToken token)
    {
        if (ids.Length == 0) return [];
        var context = new PromotionContext(PromotionChannel.Web, branchId, null,
            new DateTimeOffset(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc)));
        var prices = await catalog.PricesAsync(context.Channel, ids, token);
        var offers = (await promotions.ProductOffersAsync(context, ids, token, trustedWebOrder: true)).ToLookup(offer => offer.VariantId);
        return prices.ToDictionary(row => row.Key, row => new CatalogDisplayPrice(row.Value.Base,
            PromotionCalculator.BestUnitPrice(context, row.Key, row.Value.Base, row.Value.Minimum, offers[row.Key]).UnitPrice));
    }

    internal async Task<Dictionary<int, decimal>> BasketPricesAsync(PromotionContext context, int[] variants,
        BasketOffer[] offers, BasketPriceLine[] goods, CancellationToken token)
    {
        var prices = await catalog.PricesAsync(context.Channel, variants, token);
        var productOffers = (await promotions.ProductOffersAsync(context, variants, token, trustedWebOrder: true))
            .ToLookup(offer => offer.VariantId);
        var basketPrices = new Dictionary<int, decimal>();
        foreach (var (id, price) in prices)
        {
            var winner = PromotionCalculator.PriceBasketExtra(context, id, price.Base, price.Minimum, productOffers[id], offers, goods);
            if (winner.TierId is not null)
            {
                basketPrices.Add(id, winner.UnitPrice);
            }
        }

        return basketPrices;
    }

    internal sealed record CatalogDisplayPrice(decimal BasePrice, decimal UnitPrice);

    public async Task<Result<WebCartQuote>> QuoteCartAsync(WebOrderSubject subject, WebCartRequest cart, CancellationToken token)
    {
        var context = await ContextAsync(subject, token);
        if (context.IsFailure) return Result<WebCartQuote>.Failure(context.Error);
        return await QuoteAsync(context.Value, subject.AccountId, cart, token);
    }

    internal async Task<Result<PromotionContext>> ContextAsync(WebOrderSubject subject, CancellationToken token)
    {
        if (subject.BranchId <= 0 || !await db.Branches.AnyAsync(row => row.Id == subject.BranchId && row.IsActive, token))
            return Result<PromotionContext>.Failure(Invalid);
        int? customer = null;
        if (subject.AccountId is int account)
        {
            customer = await db.CustomerAccounts.AsNoTracking().Where(row => row.Id == account && row.IsActive &&
                db.Customers.Any(item => item.Id == row.CustomerId && item.IsActive))
                .Select(row => (int?)row.CustomerId).SingleOrDefaultAsync(token);
            if (customer is null) return Result<PromotionContext>.Failure(LoginRequired);
        }
        return Result<PromotionContext>.Success(new(PromotionChannel.Web, subject.BranchId, customer,
            new DateTimeOffset(DateTime.SpecifyKind(clock.UtcNow, DateTimeKind.Utc))));
    }

    internal async Task<Result<WebCartQuote>> QuoteAsync(PromotionContext context, int? account, WebCartRequest cart, CancellationToken token)
    {
        if (cart.Goods is null || cart.Goods.Count == 0 || cart.ExtraVariantId is <= 0 ||
            cart.Goods.Any(line => line is null || line.VariantId <= 0 || line.Quantity is <= 0 or > 1_000_000))
            return Result<WebCartQuote>.Failure(Invalid);
        bool applyCoupon = !string.IsNullOrWhiteSpace(cart.CouponCode);
        if (applyCoupon && account is null) return Result<WebCartQuote>.Failure(LoginRequired);

        var ids = cart.Goods.Select(line => line.VariantId).Concat(cart.ExtraVariantId is int extra ? [extra] : []).Distinct().ToArray();
        var prices = await catalog.PricesAsync(context.Channel, ids, token);
        if (prices.Count != ids.Length) return Result<WebCartQuote>.Failure(PromotionCampaignService.UnavailableVariant);
        var offers = (await promotions.ProductOffersAsync(context, ids, token, trustedWebOrder: true)).ToLookup(offer => offer.VariantId);
        var lines = cart.Goods.Select((line, index) =>
        {
            var price = prices[line.VariantId];
            var winner = PromotionCalculator.BestUnitPrice(context, line.VariantId, price.Base, price.Minimum, offers[line.VariantId]);
            return Line(index + 1, line.VariantId, line.Quantity, false, price, winner);
        }).ToList();
        if (cart.ExtraVariantId is int variant)
        {
            var basketOffers = await promotions.BasketOffersAsync(context, null, token, trustedWebOrder: true);
            var goods = lines.Select(line => new BasketPriceLine(line.VariantId, line.Quantity, line.Winner.UnitPrice));
            var price = prices[variant];
            var winner = PromotionCalculator.PriceBasketExtra(context, variant, price.Base, price.Minimum, offers[variant], basketOffers, goods);
            lines.Add(Line(lines.Count + 1, variant, 1, true, price, winner));
        }

        var inputs = lines.Select(line => new SalePriceLine(line.LineNo, line.Quantity, line.BaseUnitPrice,
            line.Winner.UnitPrice, line.MinimumUnitPrice)).ToArray();
        SalePricing pricing;
        try
        {
            pricing = SaleCalculator.Calculate(inputs, deliveryFee: cart.DeliveryFee);
        }
        catch (ArgumentException)
        {
            return Result<WebCartQuote>.Failure(Invalid);
        }

        long? couponVersion = null;
        decimal couponDiscount = 0m;
        if (applyCoupon)
        {
            var coupon = await coupons.QuoteAsync(cart.CouponCode!, account!.Value, inputs, context.PricedAt.UtcDateTime, token);
            if (coupon.IsFailure) return Result<WebCartQuote>.Failure(coupon.Error);
            if (coupon.Value.Pricing.Status != CouponPriceStatus.Applied)
                return Result<WebCartQuote>.Failure(Error.Conflict("القسيمة لا تنطبق على أسعار هذه السلة.", "web_coupon_not_applied"));
            couponVersion = coupon.Value.VersionId;
            couponDiscount = coupon.Value.Pricing.Discount;
            foreach (var discount in coupon.Value.Pricing.Lines)
            {
                var line = lines[discount.LineNo - 1];
                lines[discount.LineNo - 1] = line with { CouponAmount = discount.Amount, NetAmount = line.NetAmount - discount.Amount };
            }
        }

        var fingerprint = hasher.Hash(JsonSerializer.SerializeToUtf8Bytes(new
        {
            context.BranchId, context.CustomerId, AccountId = account, CouponVersion = couponVersion, Delivery = Money(cart.DeliveryFee),
            Lines = lines.Select(line => new
            {
                line.LineNo, line.VariantId, line.Quantity, line.IsExtra, Base = Money(line.BaseUnitPrice), Min = Money(line.MinimumUnitPrice),
                Price = Money(line.Winner.UnitPrice), line.Winner.VersionId, line.Winner.TierId, Coupon = Money(line.CouponAmount),
            }),
        }));
        return Result<WebCartQuote>.Success(new(lines.AsReadOnly(), pricing.GrossGoods, pricing.GoodsNet - couponDiscount,
            cart.DeliveryFee, pricing.Total - couponDiscount, couponVersion, fingerprint));
    }

    private static WebCartLine Line(int no, int variant, int quantity, bool extra, CampaignCatalog.CatalogPrice price, PromotionPrice winner) =>
        new(no, variant, quantity, extra, price.Base, price.Minimum, winner, 0m, winner.UnitPrice * quantity);

    private static string Money(decimal value) => value.ToString("G29", CultureInfo.InvariantCulture);
}
