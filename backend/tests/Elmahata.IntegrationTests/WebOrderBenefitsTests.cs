using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class WebOrderBenefitsTests(ApiFactory factory) : AccessTest(factory)
{
    [Fact]
    public async Task Concurrent_order_retries_hold_and_release_stock_and_coupon_once()
    {
        var setup = await ArrangeAsync();
        var subject = new WebOrderSubject(setup.Branch, setup.Account);
        var key = new WebBenefitKey(subject, Guid.NewGuid());
        var cart = new WebCartRequest([new(setup.Goods, 2)], null, 0m, "WEB-20");
        var quote = (await QuoteAsync(subject, cart)).Value;
        var deadline = Factory.Clock.UtcNow.AddMinutes(5);

        Task<Result<WebBenefitHold>> Reserve() =>
            WriteAsync(service => service.ReserveBenefitsAsync(key, cart, quote.Fingerprint, deadline, Token));
        var reserved = await Task.WhenAll(Reserve(), Reserve());
        reserved.ShouldAllBe(result => result.IsSuccess);
        reserved[0].Value.ShouldBe(reserved[1].Value);
        (await ReservedAsync(setup.Goods)).ShouldBe(2);

        Task<Result<WebBenefitHold>> Release() => WriteAsync(service => service.ReleaseBenefitsAsync(key, Token));
        var released = await Task.WhenAll(Release(), Release());
        released.ShouldAllBe(result => result.IsSuccess);
        released[0].Value.ShouldBe(released[1].Value);
        (await ReservedAsync(setup.Goods)).ShouldBe(0);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var id = reserved[0].Value.PriceDocumentId;
        (await db.PriceDocuments.IgnoreQueryFilters().CountAsync(row => row.WebOrderKey == key.OrderKey, Token)).ShouldBe(1);
        var use = await db.BenefitUses.IgnoreQueryFilters().SingleAsync(row => row.PriceDocumentId == id, Token);
        use.Status.ShouldBe(BenefitStatus.Released);
        (await db.BenefitEvents.IgnoreQueryFilters().CountAsync(row => row.BenefitUseId == use.Id, Token)).ShouldBe(2);
    }

    [Fact]
    public async Task Guest_receives_public_prices_and_the_extra_unit_does_not_raise_the_basket_threshold()
    {
        var setup = await ArrangeAsync();
        var subject = new WebOrderSubject(setup.Branch, null);
        var cart = new WebCartRequest([new(setup.Goods, 1)], setup.Extra, 0m, null);
        var quote = (await QuoteAsync(subject, cart)).Value;
        quote.Lines[0].Winner.UnitPrice.ShouldBe(99m);
        quote.Lines[1].Winner.UnitPrice.ShouldBe(60m);
        quote.Lines[1].Winner.TierId.ShouldBeNull();
        var higher = (await QuoteAsync(subject, cart with { Goods = [new(setup.Goods, 2)] })).Value;
        higher.Lines[1].Winner.UnitPrice.ShouldBe(40m);
        higher.Lines[1].Winner.TierId.ShouldNotBeNull();
        higher.Total.ShouldBe(238m);
        var blocked = await QuoteAsync(subject, cart with { CouponCode = "WEB-20" });
        blocked.Error!.Code.ShouldBe("web_login_required");
        (await ReservedAsync(setup.Goods)).ShouldBe(0);
    }

    [Fact]
    public async Task Pending_order_replay_releases_both_holds_once_and_only_live_holds_can_be_confirmed()
    {
        var setup = await ArrangeAsync();
        var subject = new WebOrderSubject(setup.Branch, setup.Account);
        var cart = new WebCartRequest([new(setup.Goods, 2)], null, 0m, "WEB-20");
        var quote = (await QuoteAsync(subject, cart)).Value;
        quote.Total.ShouldBe(178m);
        var key = new WebBenefitKey(subject, Guid.NewGuid());
        var deadline = Factory.Clock.UtcNow.AddMinutes(5);
        var first = await WriteAsync(service => service.ReserveBenefitsAsync(key, cart, quote.Fingerprint, deadline, Token));
        first.IsSuccess.ShouldBeTrue(first.Error?.Message);
        first.Value.Status.ShouldBe(WebBenefitStatus.Pending);
        var replay = await WriteAsync(service => service.ReserveBenefitsAsync(key, cart, quote.Fingerprint, deadline, Token));
        replay.Value.ShouldBe(first.Value);
        (await ReservedAsync(setup.Goods)).ShouldBe(2);
        (await QuoteAsync(subject, cart)).IsFailure.ShouldBeTrue();

        var released = await WriteAsync(service => service.ReleaseBenefitsAsync(key, Token));
        released.Value.Status.ShouldBe(WebBenefitStatus.Released);
        (await WriteAsync(service => service.ReleaseBenefitsAsync(key, Token))).Value.ShouldBe(released.Value);
        (await ReservedAsync(setup.Goods)).ShouldBe(0);
        (await QuoteAsync(subject, cart)).IsSuccess.ShouldBeTrue();

        key = key with { OrderKey = Guid.NewGuid() };
        (await WriteAsync(service => service.ReserveBenefitsAsync(key, cart, quote.Fingerprint, deadline, Token))).IsSuccess.ShouldBeTrue();
        Factory.Clock.Advance(TimeSpan.FromMinutes(6));
        (await WriteAsync(service => service.ConfirmBenefitsAsync(key, Token))).IsFailure.ShouldBeTrue();
        (await WriteAsync(service => service.ReleaseBenefitsAsync(key, Token))).Value.Status.ShouldBe(WebBenefitStatus.Expired);
        (await ReservedAsync(setup.Goods)).ShouldBe(0);

        key = key with { OrderKey = Guid.NewGuid() };
        var finalDeadline = Factory.Clock.UtcNow.AddMinutes(5);
        (await WriteAsync(service => service.ReserveBenefitsAsync(key, cart, quote.Fingerprint, finalDeadline, Token))).IsSuccess.ShouldBeTrue();
        var confirmed = await WriteAsync(service => service.ConfirmBenefitsAsync(key, Token));
        confirmed.Value.Status.ShouldBe(WebBenefitStatus.Confirmed);
        (await WriteAsync(service => service.ConfirmBenefitsAsync(key, Token))).Value.ShouldBe(confirmed.Value);
        (await ReservedAsync(setup.Goods)).ShouldBe(2);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var use = await db.BenefitUses.IgnoreQueryFilters().SingleAsync(
            row => row.CouponId != null && row.PriceDocumentId == confirmed.Value.PriceDocumentId, Token);
        use.Status.ShouldBe(BenefitStatus.Consumed);

        var service = scope.ServiceProvider.GetRequiredService<WebOrderBenefits>();
        await using (var tx = await db.Database.BeginTransactionAsync(Token))
        {
            var correction = new CouponCorrection("one-returned", Cancelled: false, HasReplacement: false,
                CumulativeReturnedByLine: new Dictionary<int, int> { [1] = 1 });
            (await service.RecordOrderCorrectionAsync(key, correction, Token)).IsSuccess.ShouldBeTrue();
            (await service.RecordOrderCorrectionAsync(key, correction, Token)).IsSuccess.ShouldBeTrue();
            await tx.CommitAsync(Token);
        }
        (await db.WebPriceReturns.IgnoreQueryFilters().SumAsync(row => row.Quantity, Token)).ShouldBe(1);
        Factory.CurrentUser.HasAllBranchAccess = true;
        var reader = scope.ServiceProvider.GetRequiredService<PromotionReportReader>();
        var today = DateOnly.FromDateTime(Factory.Clock.UtcNow);
        var report = await reader.ReadAsync(new PromotionReportQuery
        {
            BranchId = setup.Branch, Channel = PromotionChannel.Web, From = today.AddDays(-1), To = today.AddDays(1),
        }, export: false, Token);
        report.IsSuccess.ShouldBeTrue(report.Error?.Message);
        report.Value.IssuedDiscount.ShouldBe(42m);
        report.Value.ReturnedDiscount.ShouldBe(21m);
        report.Value.RemainingDiscount.ShouldBe(21m);
        report.Value.TrackedGoodsSold.ShouldBe(178m);
        report.Value.TrackedGoodsReturned.ShouldBe(89m);
        report.Value.Allocations.Items.ShouldAllBe(row => row.PriceDocumentId == confirmed.Value.PriceDocumentId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Web_shipment_uses_the_repriced_confirmed_hold_through_delivery_and_return(bool withCoupon)
    {
        var setup = await ArrangeAsync();
        var subject = new WebOrderSubject(setup.Branch, withCoupon ? setup.Account : null);
        var key = new WebBenefitKey(subject, Guid.NewGuid());

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actor = await db.Users.Select(row => row.Id).SingleAsync(Token);
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = actor;
        Factory.CurrentUser.BranchId = setup.Branch;
        Factory.CurrentUser.HasAllBranchAccess = true;

        var company = new ShippingCompany { Name = "Web carrier", NormalizedName = "WEB CARRIER" };
        var governorate = await db.Governorates.Where(row => row.IsActive).OrderBy(row => row.Id).FirstAsync(Token);
        db.ShippingCompanies.Add(company);
        await db.SaveChangesAsync(Token);

        var now = Factory.Clock.UtcNow;
        var changeAt = now.AddMinutes(1);
        db.ShippingRates.AddRange(
            new ShippingRate
            {
                CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 15m,
                EffectiveFromUtc = now, EffectiveToUtc = changeAt, CreatedAtUtc = now, CreatedById = actor,
            },
            new ShippingRate
            {
                CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 25m,
                EffectiveFromUtc = changeAt, CreatedAtUtc = now, CreatedById = actor,
            });
        await db.SaveChangesAsync(Token);

        var quoteService = scope.ServiceProvider.GetRequiredService<ShippingQuoteService>();
        var destination = new QuoteShippingRateRequest
        {
            BranchId = setup.Branch, CompanyId = company.Id, GovernorateId = governorate.Id,
        };
        var originalRate = (await quoteService.QuoteAsync(destination, Token)).Value;
        originalRate.Amount.ShouldBe(15m);
        var cart = new WebCartRequest([new(setup.Goods, 2)], null, originalRate.Amount, withCoupon ? "WEB-20" : null);
        var original = (await QuoteAsync(subject, cart)).Value;

        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var currentRate = (await quoteService.QuoteAsync(destination, Token)).Value;
        currentRate.RateId.ShouldNotBe(originalRate.RateId);
        currentRate.Amount.ShouldBe(25m);
        cart = cart with { DeliveryFee = currentRate.Amount };
        var repriced = (await QuoteAsync(subject, cart)).Value;
        repriced.Fingerprint.ShouldNotBe(original.Fingerprint);
        repriced.GoodsNet.ShouldBe(withCoupon ? 178m : 198m);
        repriced.Total.ShouldBe(original.Total + 10m);
        repriced.CouponVersionId.HasValue.ShouldBe(withCoupon);

        var deadline = Factory.Clock.UtcNow.AddMinutes(5);
        var rejected = await WriteAsync(service => service.ReserveBenefitsAsync(key, cart, original.Fingerprint, deadline, Token));
        rejected.Error?.Code.ShouldBe("web_quote_changed");
        (await ReservedAsync(setup.Goods)).ShouldBe(0);
        (await db.PriceDocuments.IgnoreQueryFilters().AnyAsync(row => row.WebOrderKey == key.OrderKey, Token)).ShouldBeFalse();

        var held = await WriteAsync(service => service.ReserveBenefitsAsync(key, cart, repriced.Fingerprint, deadline, Token));
        held.IsSuccess.ShouldBeTrue(held.Error?.Message);
        var confirmed = await WriteAsync(service => service.ConfirmBenefitsAsync(key, Token));
        confirmed.Value.Status.ShouldBe(WebBenefitStatus.Confirmed);
        confirmed.Value.PriceDocumentId.ShouldBe(held.Value.PriceDocumentId);
        var document = await db.PriceDocuments.SingleAsync(row => row.Id == confirmed.Value.PriceDocumentId, Token);
        document.WebOrderKey.ShouldBe(key.OrderKey);
        document.AccountId.ShouldBe(subject.AccountId);
        document.DeliveryFee.ShouldBe(25m);
        document.Total.ShouldBe(repriced.Total);
        (await ReservedAsync(setup.Goods)).ShouldBe(2);

        // Simulate the fulfillment handoff owned by Group 9 using the confirmed price document.
        int customerId;
        if (document.CustomerId is int accountCustomerId)
        {
            customerId = accountCustomerId;
        }
        else
        {
            var guest = new Customer
            {
                FullName = "Guest recipient", SearchName = "guest recipient",
                Phone = "01098765432", NormalizedPhone = "+201098765432",
            };
            db.Customers.Add(guest);
            await db.SaveChangesAsync(Token);
            customerId = guest.Id;
        }

        var shipment = new ShippingOrder
        {
            BranchId = setup.Branch, Number = "SH-WEB-1", SourceKind = ShippingSourceKind.Web, Status = ShippingStatus.Ready,
            WebOrderKey = key.OrderKey, PriceDocumentId = document.Id, CustomerId = customerId,
            RateId = currentRate.RateId, CompanyId = company.Id, GovernorateId = governorate.Id,
            CompanyNameSnapshot = currentRate.CompanyName, GovernorateSnapshot = currentRate.GovernorateName,
            City = "Cairo", Address = "1 Web Street", RecipientName = "Web recipient", RecipientPhone = "01098765432",
            GoodsNet = document.GoodsNet, DeliveryFee = document.DeliveryFee, Total = document.Total,
            PaidAtDispatch = withCoupon ? document.DeliveryFee : 0m,
            CodExpected = withCoupon ? document.GoodsNet : document.Total,
            CreatedById = actor, CreatedAtUtc = Factory.Clock.UtcNow, LastEventAtUtc = Factory.Clock.UtcNow,
        };
        db.ShippingOrders.Add(shipment);
        await db.SaveChangesAsync(Token);

        var dispatch = scope.ServiceProvider.GetRequiredService<ShippingDispatchService>();
        var dispatched = await dispatch.DispatchAsync(shipment.Id, setup.Branch, new(), Token);
        dispatched.Value.Status.ShouldBe(ShippingStatus.Dispatched);
        var delivery = scope.ServiceProvider.GetRequiredService<ShippingDeliveryService>();
        var confirmation = new ConfirmShippingDeliveryRequest { CodCollected = shipment.CodExpected };
        var delivered = await delivery.ConfirmAsync(shipment.Id, setup.Branch, confirmation, null, Token);
        delivered.Value.Status.ShouldBe(ShippingStatus.Delivered);
        (await delivery.ConfirmAsync(shipment.Id, setup.Branch, confirmation, null, Token)).Value.ShouldBe(delivered.Value);

        var correction = new CouponCorrection("web-shipment-return", Cancelled: false, HasReplacement: false,
            CumulativeReturnedByLine: new Dictionary<int, int> { [1] = 1 });
        var benefits = scope.ServiceProvider.GetRequiredService<WebOrderBenefits>();
        await using (var tx = await db.Database.BeginTransactionAsync(Token))
        {
            var returned = await benefits.RecordOrderCorrectionAsync(key, correction, Token);
            returned.IsSuccess.ShouldBeTrue(returned.Error?.Message);
            (await benefits.RecordOrderCorrectionAsync(key, correction, Token)).IsSuccess.ShouldBeTrue();
            await tx.CommitAsync(Token);
        }

        var priceReturn = await db.WebPriceReturns.SingleAsync(row => row.Line.PriceDocumentId == document.Id, Token);
        priceReturn.Quantity.ShouldBe(1);
        priceReturn.EventKey.ShouldBe(correction.EventKey);
        var deliveryEntries = await db.CarrierEntries.Where(row => row.ShippingOrderId == shipment.Id)
            .OrderBy(row => row.Id).Select(row => row.SignedAmount).ToListAsync(Token);
        deliveryEntries.ShouldBe(new[] { shipment.CodExpected, -25m });
        (await db.ShippingEvents.CountAsync(row => row.ShippingOrderId == shipment.Id &&
            row.EventType == ShippingEventKind.Delivered, Token)).ShouldBe(1);
        (await ReservedAsync(setup.Goods)).ShouldBe(2);
        (await db.SaleInvoices.AnyAsync(Token)).ShouldBeFalse();
        var couponUse = await db.BenefitUses.SingleOrDefaultAsync(row => row.PriceDocumentId == document.Id &&
            row.CouponId != null, Token);
        if (withCoupon)
        {
            couponUse.ShouldNotBeNull();
            couponUse.Status.ShouldBe(BenefitStatus.Consumed);
        }
        else
        {
            couponUse.ShouldBeNull();
        }
    }

    private async Task<(int Branch, int Goods, int Extra, int Account)> ArrangeAsync()
    {
        await SeedAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int branch = await db.Branches.Where(row => row.IsMain).Select(row => row.Id).SingleAsync(Token);
        int actor = await db.Users.Select(row => row.Id).SingleAsync(Token);
        var now = Factory.Clock.UtcNow;
        var buyer = new Customer { FullName = "Web customer", SearchName = "web customer",
            Phone = "01012345678", NormalizedPhone = "+201012345678" };
        var goods = Variant("Web goods", 130m, 110m);
        var extra = Variant("Web extra", 60m, null);
        var coupon = new Coupon { NormalizedCode = "WEB-20", Status = CampaignStatus.Enabled };
        db.AddRange(buyer, goods, extra, coupon);
        await db.SaveChangesAsync(Token);
        var account = new CustomerAccount { CustomerId = buyer.Id, Email = "web@example.test" };
        db.AddRange(account,
            new StockLevel { BranchId = branch, VariantId = goods.Id, Quantity = 10 },
            new StockLevel { BranchId = branch, VariantId = extra.Id, Quantity = 10 });
        db.PromotionTargets.Add(new PromotionTarget
        {
            Version = Version(PromotionKind.Product), VariantId = goods.Id, Mode = OfferPriceMode.FixedPrice, Value = 99m,
        });
        db.BasketTiers.Add(new PromotionBasketTier
        {
            Version = Version(PromotionKind.BasketExtra), ExtraVariantId = extra.Id,
            Threshold = 100m, Mode = OfferPriceMode.FixedPrice, Value = 40m,
        });
        db.CouponVersions.Add(new CouponVersion
        {
            CouponId = coupon.Id, VersionNo = 1, CreatedAtUtc = now, CreatedById = actor, PublishedAtUtc = now,
            StartsAtUtc = now, EndsAtUtc = now.AddMinutes(30), Audience = CouponAudience.AllAccounts,
            Mode = SaleDiscountMode.Amount, Value = 20m, AllowOnDiscountedItems = true, MaxUsers = 1,
        });
        await db.SaveChangesAsync(Token);
        return (branch, goods.Id, extra.Id, account.Id);

        PromotionVersion Version(PromotionKind kind) => new()
        {
            Promotion = new Promotion { Channel = PromotionChannel.Web, BranchId = branch, Kind = kind, Status = CampaignStatus.Enabled },
            VersionNo = 1, Name = kind.ToString(), CreatedAtUtc = now, CreatedById = actor, PublishedAtUtc = now,
            StartsAtUtc = now, EndsAtUtc = now.AddMinutes(30), DisplayPeriod = PromotionDisplayPeriod.Custom,
            AllBasketGoods = kind == PromotionKind.BasketExtra,
        };
    }

    private static ProductVariant Variant(string name, decimal salePrice, decimal? webPrice) =>
        new() { Product = new Product { Name = name }, DisplayName = name, SalePrice = salePrice, WebPrice = webPrice, MinSalePrice = 30m };

    private async Task<Result<WebCartQuote>> QuoteAsync(WebOrderSubject subject, WebCartRequest cart)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<WebCartPricing>().QuoteCartAsync(subject, cart, Token);
    }

    private async Task<int> ReservedAsync(int variant)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().StockLevels.IgnoreQueryFilters()
            .Where(row => row.VariantId == variant).Select(row => row.ReservedQuantity).SingleAsync(Token);
    }

    private async Task<Result<WebBenefitHold>> WriteAsync(Func<WebOrderBenefits, Task<Result<WebBenefitHold>>> write)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Token);
        var result = await write(scope.ServiceProvider.GetRequiredService<WebOrderBenefits>());
        if (result.IsSuccess) await transaction.CommitAsync(Token);
        return result;
    }
}
