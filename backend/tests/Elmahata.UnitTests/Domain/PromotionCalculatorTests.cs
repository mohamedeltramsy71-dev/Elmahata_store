using Elmahata.Domain.Promotions;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class PromotionCalculatorTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 13, 0, 0, 0, TimeSpan.FromHours(2));
    private static readonly IReadOnlySet<int> NoCustomers = new HashSet<int>();
    private static readonly PromotionContext Store = new(PromotionChannel.Store, 1, 1, Start);
    private static readonly PromotionContext Web = Store with { Channel = PromotionChannel.Web };

    [Fact]
    public void Applies_Cairo_start_inclusively_and_end_exclusively()
    {
        var terms = Terms(1);

        terms.StartsAtUtc.ShouldBe(new DateTimeOffset(2026, 12, 12, 22, 0, 0, TimeSpan.Zero));
        terms.IsEligible(Store with { PricedAt = Start.AddTicks(-1) }, NoCustomers).ShouldBeFalse();
        terms.IsEligible(Store with { PricedAt = Start.ToUniversalTime() }, NoCustomers).ShouldBeTrue();
        terms.IsEligible(Store with { PricedAt = Start.AddDays(1).AddTicks(-1) }, NoCustomers).ShouldBeTrue();
        terms.IsEligible(Store with { PricedAt = Start.AddDays(1) }, NoCustomers).ShouldBeFalse();
    }

    [Fact]
    public void Checks_publication_supersession_channel_branch_and_enabled_state()
    {
        new PromotionTerms(1, 1, PromotionChannel.Store, 1, Start, Start.AddDays(1), null)
            .IsEligible(Store, NoCustomers).ShouldBeFalse();
        new PromotionTerms(1, 1, PromotionChannel.Store, 1, Start, Start.AddDays(1), Start.AddMinutes(1))
            .IsEligible(Store, NoCustomers).ShouldBeFalse();
        new PromotionTerms(1, 1, PromotionChannel.Store, 1, Start, Start.AddDays(1), Start, enabled: false)
            .IsEligible(Store, NoCustomers).ShouldBeFalse();
        new PromotionTerms(1, 1, PromotionChannel.Store, 1, Start, Start.AddDays(1), Start, supersededAt: Start)
            .IsEligible(Store, NoCustomers).ShouldBeFalse();
        Terms(1).IsEligible(Web, NoCustomers).ShouldBeFalse();
        Terms(1, branch: 2).IsEligible(Store, NoCustomers).ShouldBeFalse();
        Terms(1).IsEligible(Store with { BranchId = 2 }, NoCustomers).ShouldBeTrue();
    }

    [Fact]
    public void A_full_campaign_keeps_eligibility_for_an_existing_customer()
    {
        var terms = Terms(1, limit: 1);
        var known = new HashSet<int> { 1 };

        terms.IsEligible(Store, known).ShouldBeTrue();
        terms.IsEligible(Store with { CustomerId = 2 }, known).ShouldBeFalse();
        terms.IsEligible(Store with { CustomerId = null }, NoCustomers).ShouldBeFalse();
        terms.IsEligible(Store with { CustomerId = 2 }, NoCustomers).ShouldBeTrue();
        Terms(2).IsEligible(Store with { CustomerId = null }, known).ShouldBeTrue();
    }

    [Fact]
    public void Best_product_price_reacts_to_catalog_changes_and_respects_the_minimum()
    {
        ProductOffer[] offers =
        [
            new(Terms(1), 9, new OfferPrice(OfferPriceMode.Percentage, 20m), NoCustomers),
            new(Terms(2), 9, Fixed(220m), NoCustomers),
            new(Terms(3), 8, Fixed(50m), NoCustomers),
        ];

        PromotionCalculator.BestUnitPrice(Store, 9, 300m, 100m, offers).ShouldBe(new PromotionPrice(220m, PromotionId: 2, VersionId: 2));
        PromotionCalculator.BestUnitPrice(Store, 9, 250m, 100m, offers).ShouldBe(new PromotionPrice(200m, PromotionId: 1, VersionId: 1));
        PromotionCalculator.BestUnitPrice(Store, 9, 250m, 210m, offers).UnitPrice.ShouldBe(220m);
        PromotionCalculator.BestUnitPrice(Store, 9, 220m, 210m, offers).ShouldBe(new PromotionPrice(220m));
    }

    [Fact]
    public void Uses_channel_catalog_prices_and_breaks_ties_before_considering_a_manual_override()
    {
        var capped = new ProductOffer(Terms(1, limit: 1), 9, Fixed(80m), NoCustomers);
        var open = new ProductOffer(Terms(2), 9, Fixed(80m), NoCustomers);
        var otherOpen = new ProductOffer(Terms(3), 9, Fixed(80m), NoCustomers);

        PromotionCalculator.BaseUnitPrice(PromotionChannel.Store, 100m, 120m).ShouldBe(100m);
        PromotionCalculator.BaseUnitPrice(PromotionChannel.Web, 100m, 120m).ShouldBe(120m);
        PromotionCalculator.BaseUnitPrice(PromotionChannel.Web, 100m, null).ShouldBe(100m);
        PromotionCalculator.BestUnitPrice(Store, 9, 100m, 75m, [otherOpen, open, capped], 80m)
            .ShouldBe(new PromotionPrice(80m, PromotionId: 2, VersionId: 2));
        PromotionCalculator.BestUnitPrice(Store, 9, 100m, 75m, [open], 70m)
            .ShouldBe(new PromotionPrice(70m, IsManual: true));
    }

    [Theory]
    [InlineData(9999, null)]
    [InlineData(10000, 1)]
    [InlineData(19999, 1)]
    [InlineData(20000, 2)]
    public void Evaluates_the_highest_tier_on_eligible_goods_excluding_extras(int cents, int? tierId)
    {
        BasketPriceLine[] lines = [new(4, 1, cents / 100m), new(5, 2, 200m), new(8, 1, 60m, IsBasketExtra: true)];
        var tier = PromotionCalculator.SelectTier(Basket(), Web, lines);
        (tier?.Id).ShouldBe((long?)tierId);
    }

    [Fact]
    public void Compares_an_extra_price_to_product_offers_and_reprices_after_cart_changes()
    {
        var ordinary = new ProductOffer(Terms(3, PromotionChannel.Web), 8, Fixed(45m), NoCustomers);
        var basket = Basket();

        PromotionCalculator.PriceBasketExtra(Web, 8, 65m, 30m, [ordinary], [basket], [new(4, 1, 100m)])
            .ShouldBe(new PromotionPrice(45m, PromotionId: 3, VersionId: 3));
        PromotionCalculator.PriceBasketExtra(Web, 8, 65m, 30m, [ordinary], [basket], [new(4, 1, 200m)])
            .ShouldBe(new PromotionPrice(40m, PromotionId: 1, VersionId: 1, TierId: 2));
        PromotionCalculator.PriceBasketExtra(Web, 8, 65m, 30m, [], [basket], [new(4, 1, 99.99m), new(8, 1, 65m, true)])
            .ShouldBe(new PromotionPrice(65m));
    }

    private static BasketOffer Basket() =>
        new(Terms(1, PromotionChannel.Web), new HashSet<int> { 4 },
            [new(2, 200m, 8, Fixed(40m)), new(1, 100m, 8, Fixed(50m))], NoCustomers);

    private static OfferPrice Fixed(decimal price) => new(OfferPriceMode.FixedPrice, price);

    private static PromotionTerms Terms(long id, PromotionChannel channel = PromotionChannel.Store, int? branch = null, int? limit = null) =>
        new(id, id, channel, branch, Start, Start.AddDays(1), Start, customerLimit: limit);
}
