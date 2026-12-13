using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class PromotionCampaignTests(ApiFactory factory) : CatalogTestBase(factory)
{
    private const string Store = "/api/v1/product-discounts";
    private const string Web = "/api/v1/web-discounts";
    private const string Offers = "/api/v1/offers";

    [Fact]
    public async Task Campaigns_are_independent_by_channel_and_expiry_uses_the_current_catalog_price()
    {
        using var owner = await OwnerClientAsync();
        int variantId = await AddVariantAsync("Cable", 100m, 140m);
        var now = Factory.Clock.UtcNow;
        var store = await CreateAsync(owner, Store, ProductTerms(variantId, 80m, now.AddMinutes(-1), now.AddMinutes(8)));
        var web = await CreateAsync(owner, Web, ProductTerms(variantId, 120m, now.AddMinutes(-1), now.AddMinutes(8)));

        using var search = await owner.GetAsync($"{Web}/variants?q=Cabl", Token);
        search.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(search)).GetProperty("items")[0].GetProperty("variantId").GetInt32().ShouldBe(variantId);
        using var lookup = await owner.GetAsync($"{Store}/variants?code=CAMP-Cable", Token);
        lookup.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(lookup)).GetProperty("items")[0].GetProperty("variantId").GetInt32().ShouldBe(variantId);

        using var preview = await owner.PostAsync($"{Store}/{store}/preview", null, Token);
        preview.StatusCode.ShouldBe(HttpStatusCode.OK);
        UnitPrice((await BodyAsync(preview))[0]).ShouldBe(80m);
        (await ActivePriceAsync(owner, Store, variantId)).ShouldBe(100m);
        _ = await ChangeAsync(owner, Store, store, "publish", 1);
        _ = await ChangeAsync(owner, Web, web, "publish", 1);
        (await ActivePriceAsync(owner, Store, variantId)).ShouldBe(80m);
        (await ActivePriceAsync(owner, Web, variantId)).ShouldBe(120m);
        using var campaigns = await owner.GetAsync($"{Web}?activeOnly=true&displayPeriod=Custom", Token);
        campaigns.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(campaigns)).GetProperty("items")[0].GetProperty("id").GetInt64().ShouldBe(web);

        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var variant = await db.ProductVariants.SingleAsync(row => row.Id == variantId, Token);
            variant.SalePrice = 110m;
            variant.WebPrice = 150m;
            await db.SaveChangesAsync(Token);
        }

        (await ActivePriceAsync(owner, Web, variantId)).ShouldBe(120m);
        Factory.Clock.Advance(TimeSpan.FromMinutes(9));
        (await ActivePriceAsync(owner, Store, variantId)).ShouldBe(110m);
        (await ActivePriceAsync(owner, Web, variantId)).ShouldBe(150m);
        using var expired = await owner.GetAsync($"{Web}?activeOnly=true&displayPeriod=Custom", Token);
        (await BodyAsync(expired)).GetProperty("items").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task A_scheduled_revision_keeps_the_current_version_until_cutover_and_can_be_stopped()
    {
        using var owner = await OwnerClientAsync();
        int variantId = await AddVariantAsync("Charger", 100m, null);
        var now = Factory.Clock.UtcNow;
        long id = await CreateAsync(owner, Store,
            ProductTerms(variantId, 85m, now.AddMinutes(-1), now.AddMinutes(20)), allBranches: true);
        _ = await ChangeAsync(owner, Store, id, "publish", 1);
        using var update = await SendAsync(owner, HttpMethod.Put, $"{Store}/{id}", new
        {
            ExpectedVersionNo = 1,
            Terms = ProductTerms(variantId, 75m, now.AddMinutes(5), now.AddMinutes(20)),
        });
        update.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(update)).GetProperty("activeVersionNo").GetInt32().ShouldBe(1);

        using var stale = await SendAsync(owner, HttpMethod.Post, $"{Store}/{id}/publish", new { ExpectedVersionNo = 1 });
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        _ = await ChangeAsync(owner, Store, id, "publish", 2);
        (await ActivePriceAsync(owner, Store, variantId)).ShouldBe(85m);
        Factory.Clock.Advance(TimeSpan.FromMinutes(6));
        (await ActivePriceAsync(owner, Store, variantId)).ShouldBe(75m);
        _ = await ChangeAsync(owner, Store, id, "stop", 2);
        (await ActivePriceAsync(owner, Store, variantId)).ShouldBe(100m);
        (await RecordsAsync(ActivityActions.PromotionPublished)).Count.ShouldBe(2);
        (await RecordsAsync(ActivityActions.PromotionStopped)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task Basket_uses_goods_after_product_discounts_and_draft_has_no_active_quote()
    {
        using var owner = await OwnerClientAsync();
        int goods = await AddVariantAsync("Adapter", 120m, 120m);
        int extra = await AddVariantAsync("Pouch", 70m, null);
        var now = Factory.Clock.UtcNow;
        long product = await CreateAsync(owner, Web, ProductTerms(goods, 99m, now.AddMinutes(-1), now.AddMinutes(20)));
        long basket = await CreateAsync(owner, Offers, new
        {
            Name = "Basket extra",
            StartsAtUtc = now.AddMinutes(-1),
            EndsAtUtc = now.AddMinutes(20),
            DisplayPeriod = "Custom",
            Targets = new[] { new { VariantId = goods } },
            Tiers = new[] { new { Threshold = 100m, ExtraVariantId = extra, Mode = "FixedPrice", Value = 50m } },
        });
        var cart = new { Goods = new[] { new { VariantId = goods, Quantity = 1 } } };
        using var preview = await owner.PostAsJsonAsync($"{Offers}/{basket}/preview", cart, Token);
        preview.StatusCode.ShouldBe(HttpStatusCode.OK);
        UnitPrice((await BodyAsync(preview))[0].GetProperty("extra")).ShouldBe(50m);
        using var draft = await owner.PostAsJsonAsync($"{Offers}/active", cart, Token);
        (await BodyAsync(draft)).GetArrayLength().ShouldBe(0);

        _ = await ChangeAsync(owner, Offers, basket, "publish", 1);
        using var eligible = await owner.PostAsJsonAsync($"{Offers}/active", cart, Token);
        UnitPrice((await BodyAsync(eligible))[0].GetProperty("extra")).ShouldBe(50m);
        _ = await ChangeAsync(owner, Web, product, "publish", 1);
        using var belowThreshold = await owner.PostAsJsonAsync($"{Offers}/active", cart, Token);
        (await BodyAsync(belowThreshold)).GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task Store_staff_can_create_locally_and_need_separate_approval_to_publish()
    {
        using var owner = await OwnerClientAsync();
        int variantId = await AddVariantAsync("Case", 100m, null);
        var user = await AddStaffAsync(UserType.DesktopStaff);
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var entry = await db.Users.SingleAsync(row => row.Id == user.Id, Token);
            entry.BranchId = await db.Branches.Where(row => row.IsMain).Select(row => row.Id).SingleAsync(Token);
            await db.SaveChangesAsync(Token);
            user.BranchId = entry.BranchId;
        }
        await SetPermissionAsync(user.Id, "ProductDiscounts.Create", PermissionEffect.Allow);
        using var staff = ClientOf(user);
        var now = Factory.Clock.UtcNow;
        var terms = ProductTerms(variantId, 75m, now.AddMinutes(-1), now.AddMinutes(20));
        using var global = await SendAsync(staff, HttpMethod.Post, Store, new { AllBranches = true, Terms = terms });
        global.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        long id = await CreateAsync(staff, Store, terms);
        using var denied = await SendAsync(staff, HttpMethod.Post, $"{Store}/{id}/publish", new { ExpectedVersionNo = 1 });
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await SetPermissionAsync(user.Id, "ProductDiscounts.Approve", PermissionEffect.Allow);
        _ = await ChangeAsync(staff, Store, id, "publish", 1);
        (await ActivePriceAsync(owner, Store, variantId)).ShouldBe(75m);
    }

    private async Task<int> AddVariantAsync(string name, decimal salePrice, decimal? webPrice)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var variant = new ProductVariant
        {
            Product = new Product { Name = name, SearchText = SearchNormalizer.Normalize(name) },
            DisplayName = name, SearchText = SearchNormalizer.Normalize(name), SalePrice = salePrice, WebPrice = webPrice, MinSalePrice = 30m,
        };
        variant.Codes.Add(new ProductCode { Code = $"CAMP-{name}", CodeType = ProductCodeType.Code1, IsPrimary = true });
        db.ProductVariants.Add(variant);
        await db.SaveChangesAsync(Token);
        return variant.Id;
    }

    private static object ProductTerms(int variantId, decimal price, DateTime startsAtUtc, DateTime endsAtUtc) => new
    {
        Name = "Price offer", StartsAtUtc = startsAtUtc, EndsAtUtc = endsAtUtc, DisplayPeriod = "Custom",
        Targets = new[] { new { VariantId = variantId, Mode = "FixedPrice", Value = price } },
    };

    private static async Task<long> CreateAsync(HttpClient client, string route, object terms, bool allBranches = false)
    {
        using var response = await SendAsync(client, HttpMethod.Post, route, new { AllBranches = allBranches, Terms = terms });
        response.StatusCode.ShouldBe(HttpStatusCode.Created, await response.Content.ReadAsStringAsync(Token));
        return (await BodyAsync(response)).GetProperty("id").GetInt64();
    }

    private static async Task<JsonElement> ChangeAsync(HttpClient client, string route, long id, string action, int version)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"{route}/{id}/{action}", new { ExpectedVersionNo = version });
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return await BodyAsync(response);
    }

    private static async Task<decimal> ActivePriceAsync(HttpClient client, string route, int variantId)
    {
        using var response = await client.GetAsync($"{route}/active?variantId={variantId}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Token));
        return UnitPrice(await BodyAsync(response));
    }

    private static decimal UnitPrice(JsonElement quote) => quote.GetProperty("price").GetProperty("unitPrice").GetDecimal();

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, HttpMethod method, string path, object body)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await client.SendAsync(request, Token);
    }
}

public sealed class PromotionCampaignRoutingTests
{
    [Fact]
    public async Task Every_campaign_route_requires_authentication_before_running_its_action()
    {
        await using var factory = new ApiFactory();
        using var client = factory.CreateClient();
        var token = TestContext.Current.CancellationToken;
        foreach (var route in new[] { "product-discounts", "web-discounts", "offers" })
        {
            using var read = await client.GetAsync($"/api/v1/{route}", token);
            read.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var publish = await client.PostAsJsonAsync($"/api/v1/{route}/1/publish", new { ExpectedVersionNo = 1 }, token);
            publish.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }
    }
}
