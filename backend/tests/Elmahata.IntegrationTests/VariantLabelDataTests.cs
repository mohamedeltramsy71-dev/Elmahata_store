using System.Net;
using System.Text.Json;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The data a barcode label is drawn from.</summary>
[Collection(DatabaseTestGroup.Name)]
public class VariantLabelDataTests : StockCountTestBase
{
    public VariantLabelDataTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task A_label_shows_the_name_the_primary_code_the_sale_price_and_the_store()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Case X");
        await SetPriceAsync(variant, 125.5m);
        await AddCodeAsync(variant, "B-1", primary: true);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync(Url(variant), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(response);
        body.GetProperty("variantId").GetInt32().ShouldBe(variant);
        body.GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        body.GetProperty("copies").GetInt32().ShouldBe(1);
        var label = body.GetProperty("labels").EnumerateArray().Single();
        label.GetProperty("displayName").GetString().ShouldBe("Case X");
        label.GetProperty("code").GetString().ShouldBe("B-1");
        label.GetProperty("codeType").GetString().ShouldBe("Barcode");
        label.GetProperty("price").GetDecimal().ShouldBe(125.5m);
    }

    [Fact]
    public async Task Each_copy_is_one_label()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Case X");
        await AddCodeAsync(variant, "B-1", primary: true);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var three = await owner.GetAsync(Url(variant, 3), Token);
        using var most = await owner.GetAsync(Url(variant, 500), Token);

        (await BodyAsync(three)).GetProperty("labels").GetArrayLength().ShouldBe(3);
        (await BodyAsync(most)).GetProperty("labels").GetArrayLength().ShouldBe(500);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(501)]
    public async Task The_number_of_copies_is_from_one_to_five_hundred(int copies)
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Case X");
        await AddCodeAsync(variant, "B-1", primary: true);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync(Url(variant, copies), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_variant_without_an_active_code_cannot_be_printed()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Case X");
        await AddCodeAsync(variant, "B-1", primary: true, active: false);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync(Url(variant), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BodyAsync(response)).GetProperty("code").GetString().ShouldBe("variant_has_no_code");
    }

    [Fact]
    public async Task When_the_primary_code_is_off_the_oldest_active_one_is_used()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Case X");
        await AddCodeAsync(variant, "OFF", primary: true, active: false);
        await AddCodeAsync(variant, "SECOND", primary: false);
        await AddCodeAsync(variant, "THIRD", primary: false);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync(Url(variant), Token);

        (await BodyAsync(response)).GetProperty("labels")[0].GetProperty("code").GetString().ShouldBe("SECOND");
    }

    [Fact]
    public async Task An_inactive_variant_still_prints()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Old case", active: false);
        await AddCodeAsync(variant, "B-1", primary: true);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync(Url(variant), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_variant_that_does_not_exist_is_not_found()
    {
        await PrepareAsync();
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync(Url(999_999), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_permission_is_needed_and_the_cost_is_never_shown()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Case X");
        await AddCodeAsync(variant, "B-1", primary: true);
        using var without = ClientOf(await AddStaffAsync(UserType.DesktopStaff));
        using var with = ClientOf(await AddBranchStaffAsync(Main, "Products.Print"));

        using var refused = await without.GetAsync(Url(variant), Token);
        using var allowed = await with.GetAsync(Url(variant), Token);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await allowed.Content.ReadAsStringAsync(Token)).ToLowerInvariant().ShouldNotContain("cost");
    }

    [Fact]
    public async Task Without_signing_in_nothing_is_reachable()
    {
        await PrepareAsync();
        var variant = await AddVariantAsync("Case X");
        using var anonymous = Factory.CreateClient();

        using var response = await anonymous.GetAsync(Url(variant), Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static string Url(int variant, int? copies = null) =>
        $"/api/v1/variants/{Text(variant)}/label-data" + (copies is { } count ? $"?copies={Text(count)}" : string.Empty);

    private Task SetPriceAsync(int variant, decimal price) =>
        ReadAsync(async context =>
        {
            (await context.ProductVariants.IgnoreQueryFilters().SingleAsync(item => item.Id == variant, Token)).SalePrice = price;
            await context.SaveChangesAsync(Token);

            return 0;
        });

    private async Task AddCodeAsync(int variant, string code, bool primary, bool active = true)
    {
        await ReadAsync(async context =>
        {
            context.ProductCodes.Add(new ProductCode
            {
                VariantId = variant,
                Code = code,
                CodeType = ProductCodeType.Barcode,
                IsPrimary = primary,
                IsActive = active,
                CreatedAtUtc = DateTime.UtcNow,
                CreatedById = OwnerId,
            });
            await context.SaveChangesAsync(Token);

            return 0;
        });
    }
}
