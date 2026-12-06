using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Codes of variants, and finding a variant by a code or by words.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ProductCodeTests : CatalogTestBase
{
    private const string Products = "/api/v1/products";
    private const string Variants = "/api/v1/variants";
    private const string Codes = "/api/v1/codes";

    public ProductCodeTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task First_code_is_primary_and_the_next_is_not_and_text_is_trimmed()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");

        using var first = await AddCodeAsync(client, variant, "  6221234567890  ");
        using var second = await AddCodeAsync(client, variant, "ABC-2");

        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        var one = await BodyAsync(first);
        one.GetProperty("code").GetString().ShouldBe("6221234567890");
        one.GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
        one.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(second)).GetProperty("isPrimary").GetBoolean().ShouldBeFalse();
        (await RecordsAsync(ActivityActions.ProductCodeAdded)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_code_asked_to_be_primary_takes_the_place_of_the_old_one()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");
        var old = await CodeIdAsync(client, variant, "A-1");

        using var added = await AddCodeAsync(client, variant, "A-2", isPrimary: true);

        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(added)).GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
        await using var scope = CreateScope();
        var codes = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ProductCodes.OrderBy(code => code.Id).ToListAsync(Token);
        codes.Select(code => code.IsPrimary).ShouldBe(new[] { false, true });
        codes[0].Id.ShouldBe(old);
        (await RecordsAsync(ActivityActions.ProductCodeUpdated)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Blank_code_gets_an_internal_code_that_never_repeats()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");
        var other = await VariantAsync(client, "Cable");

        using var first = await AddCodeAsync(client, variant, null);
        using var second = await AddCodeAsync(client, other, "   ");
        using var typed = await AddCodeAsync(client, variant, "EK99999999");

        var one = (await BodyAsync(first)).GetProperty("code").GetString()!;
        var two = (await BodyAsync(second)).GetProperty("code").GetString()!;
        Regex.IsMatch(one, "^EK[0-9]{8}$").ShouldBeTrue();
        Regex.IsMatch(two, "^EK[0-9]{8}$").ShouldBeTrue();
        two.ShouldNotBe(one);
        typed.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Generated_code_skips_a_number_that_a_typed_code_already_uses()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");
        var other = await VariantAsync(client, "Cable");
        using var probe = await AddCodeAsync(client, variant, null);
        var next = int.Parse((await BodyAsync(probe)).GetProperty("code").GetString()![2..], CultureInfo.InvariantCulture) + 1;
        var taken = "EK" + next.ToString("D8", CultureInfo.InvariantCulture);
        using var typed = await AddCodeAsync(client, other, taken);

        using var generated = await AddCodeAsync(client, other, null);

        typed.StatusCode.ShouldBe(HttpStatusCode.Created);
        generated.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(generated)).GetProperty("code").GetString().ShouldBe("EK" + (next + 1).ToString("D8", CultureInfo.InvariantCulture));
    }

    [Fact]
    public async Task A_code_is_never_repeated_even_on_another_variant_or_when_off_or_in_other_case()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");
        var other = await VariantAsync(client, "Cable");
        var id = await CodeIdAsync(client, variant, "abc-1");

        using var same = await AddCodeAsync(client, variant, "abc-1");
        using var elsewhere = await AddCodeAsync(client, other, "ABC-1");
        using var off = await client.PostAsync($"{Codes}/{Text(id)}/deactivate", null, Token);
        using var afterOff = await AddCodeAsync(client, other, "abc-1");

        same.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(same)).ShouldBe(ErrorCodes.ProductCodeTaken);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        afterOff.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Switching_off_the_primary_code_hands_it_to_the_oldest_active_one()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");
        var first = await CodeIdAsync(client, variant, "A-1");
        var second = await CodeIdAsync(client, variant, "A-2");
        var third = await CodeIdAsync(client, variant, "A-3");

        using var off = await client.PostAsync($"{Codes}/{Text(first)}/deactivate", null, Token);

        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(off);
        body.GetProperty("isActive").GetBoolean().ShouldBeFalse();
        body.GetProperty("isPrimary").GetBoolean().ShouldBeFalse();
        await using var scope = CreateScope();
        var codes = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ProductCodes.OrderBy(code => code.Id).ToListAsync(Token);
        codes.Select(code => (code.Id, code.IsActive, code.IsPrimary)).ShouldBe(new[]
        {
            (first, false, false),
            (second, true, true),
            (third, true, false),
        });
        (await RecordsAsync(ActivityActions.ProductCodeDeactivated)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Switching_off_the_last_code_leaves_none_and_a_new_code_becomes_primary()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");
        var only = await CodeIdAsync(client, variant, "A-1");
        using var off = await client.PostAsync($"{Codes}/{Text(only)}/deactivate", null, Token);

        using var added = await AddCodeAsync(client, variant, "A-2");

        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(added)).GetProperty("isPrimary").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Switching_off_twice_changes_nothing()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");
        var id = await CodeIdAsync(client, variant, "A-1");

        using var first = await client.PostAsync($"{Codes}/{Text(id)}/deactivate", null, Token);
        using var again = await client.PostAsync($"{Codes}/{Text(id)}/deactivate", null, Token);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.ProductCodeDeactivated)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Unknown_variant_or_code_is_not_found_and_bad_input_is_refused()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");

        using var noVariant = await AddCodeAsync(client, 999_999, "A-1");
        using var noCode = await client.PostAsync($"{Codes}/999999/deactivate", null, Token);
        using var badType = await client.PostAsJsonAsync(
            $"{Variants}/{Text(variant)}/codes",
            new { code = "A-1", codeType = 99 },
            Token);
        using var tooLong = await AddCodeAsync(client, variant, new string('9', 101));
        using var longest = await AddCodeAsync(client, variant, new string('9', 100));

        noVariant.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        noCode.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        badType.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        tooLong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        longest.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Scanner_finds_the_variant_of_an_active_code_only()
    {
        using var client = await OwnerClientAsync();
        var variant = await VariantAsync(client, "Charger");
        var id = await CodeIdAsync(client, variant, "A-1");
        await CodeIdAsync(client, variant, "A-2");

        using var found = await client.GetAsync($"{Variants}/lookup?code=%20a-2%20", Token);
        using var off = await client.PostAsync($"{Codes}/{Text(id)}/deactivate", null, Token);
        using var gone = await client.GetAsync($"{Variants}/lookup?code=A-1", Token);
        using var unknown = await client.GetAsync($"{Variants}/lookup?code=Z-9", Token);
        using var blank = await client.GetAsync($"{Variants}/lookup?code=", Token);
        using var missing = await client.GetAsync($"{Variants}/lookup", Token);

        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        var item = await BodyAsync(found);
        item.GetProperty("variantId").GetInt32().ShouldBe(variant);
        item.GetProperty("productName").GetString().ShouldBe("Charger");
        item.GetProperty("displayName").GetString().ShouldBe("Charger");
        item.GetProperty("salePrice").GetDecimal().ShouldBe(100m);
        item.GetProperty("primaryCode").GetString().ShouldBe("A-1");
        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        gone.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        blank.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Scanner_does_not_find_a_variant_or_a_product_that_is_off()
    {
        using var client = await OwnerClientAsync();
        var first = await ProductAsync(client, "Charger");
        var second = await ProductAsync(client, "Cable");
        await CodeIdAsync(client, first.Variant, "A-1");
        await CodeIdAsync(client, second.Variant, "B-1");

        using var variantOff = await client.PutAsJsonAsync(
            $"{Variants}/{Text(first.Variant)}",
            new { valueIds = Array.Empty<int>(), salePrice = 100m, minSalePrice = 80m, reorderLevel = 0, isActive = false },
            Token);
        using var productOff = await client.PutAsJsonAsync(
            $"{Products}/{Text(second.Product)}",
            new { name = "Cable", isSerialTracked = false, returnAllowed = true, isActive = false },
            Token);
        using var one = await client.GetAsync($"{Variants}/lookup?code=A-1", Token);
        using var two = await client.GetAsync($"{Variants}/lookup?code=B-1", Token);

        variantOff.StatusCode.ShouldBe(HttpStatusCode.OK);
        productOff.StatusCode.ShouldBe(HttpStatusCode.OK);
        one.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        two.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Search_finds_active_variants_by_words_and_pages()
    {
        using var client = await OwnerClientAsync();
        await ProductAsync(client, "iPhone Cover");
        await ProductAsync(client, "iPhone Charger");
        await ProductAsync(client, "Cable");
        var off = await ProductAsync(client, "iPhone Glass");
        using var productOff = await client.PutAsJsonAsync(
            $"{Products}/{Text(off.Product)}",
            new { name = "iPhone Glass", isSerialTracked = false, returnAllowed = true, isActive = false },
            Token);

        var all = await SearchAsync(client, string.Empty);
        var words = await SearchAsync(client, "?q=IPHONE%20cover");
        var phone = await SearchAsync(client, "?q=iphone");
        var second = await SearchAsync(client, "?q=iphone&page=2&pageSize=1");
        using var badPage = await client.GetAsync($"{Variants}/search?pageSize=1000", Token);

        productOff.StatusCode.ShouldBe(HttpStatusCode.OK);
        NamesOf(all).ShouldBe(new[] { "Cable", "iPhone Charger", "iPhone Cover" });
        NamesOf(words).ShouldBe(new[] { "iPhone Cover" });
        NamesOf(phone).ShouldBe(new[] { "iPhone Charger", "iPhone Cover" });
        phone.GetProperty("totalCount").GetInt32().ShouldBe(2);
        NamesOf(second).ShouldBe(new[] { "iPhone Cover" });
        badPage.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var row = words.GetProperty("items")[0];
        row.GetProperty("productName").GetString().ShouldBe("iPhone Cover");
        row.GetProperty("isSerialTracked").GetBoolean().ShouldBeFalse();
        row.GetProperty("primaryCode").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Cost_is_shown_in_a_scan_only_to_who_may_see_it()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Charger");
        await CodeIdAsync(owner, variant, "A-1");
        await SetCostAsync(variant, 55m);
        using var cashier = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));

        using var ownerScan = await owner.GetAsync($"{Variants}/lookup?code=A-1", Token);
        using var cashierScan = await cashier.GetAsync($"{Variants}/lookup?code=A-1", Token);
        using var cashierSearch = await cashier.GetAsync($"{Variants}/search?q=charger", Token);

        (await BodyAsync(ownerScan)).GetProperty("lastPurchaseCost").GetDecimal().ShouldBe(55m);
        cashierScan.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(cashierScan)).GetProperty("lastPurchaseCost").ValueKind.ShouldBe(JsonValueKind.Null);
        (await BodyAsync(cashierSearch)).GetProperty("items")[0].GetProperty("lastPurchaseCost").ValueKind
            .ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Staff_without_the_permissions_are_refused_and_a_cashier_may_only_read()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Charger");
        var code = await CodeIdAsync(owner, variant, "A-1");
        using var nobody = ClientOf(await AddStaffAsync(UserType.DesktopStaff));
        using var cashier = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));

        using var scan = await nobody.GetAsync($"{Variants}/lookup?code=A-1", Token);
        using var search = await nobody.GetAsync($"{Variants}/search", Token);
        using var added = await AddCodeAsync(nobody, variant, "A-2");
        using var off = await nobody.PostAsync($"{Codes}/{Text(code)}/deactivate", null, Token);
        using var cashierAdded = await AddCodeAsync(cashier, variant, "A-2");
        using var cashierOff = await cashier.PostAsync($"{Codes}/{Text(code)}/deactivate", null, Token);
        using var cashierScan = await cashier.GetAsync($"{Variants}/lookup?code=A-1", Token);

        foreach (var response in new[] { scan, search, added, off, cashierAdded, cashierOff })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        cashierScan.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static Task<HttpResponseMessage> AddCodeAsync(
        HttpClient client,
        int variantId,
        string? code,
        bool isPrimary = false) =>
        client.PostAsJsonAsync($"{Variants}/{Text(variantId)}/codes", new { code, isPrimary }, Token);

    private static async Task<int> CodeIdAsync(HttpClient client, int variantId, string code)
    {
        using var response = await AddCodeAsync(client, variantId, code);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private static async Task<(int Product, int Variant)> ProductAsync(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync(
            Products,
            new
            {
                name,
                isSerialTracked = false,
                returnAllowed = true,
                attributeIds = Array.Empty<int>(),
                variant = new { valueIds = Array.Empty<int>(), salePrice = 100m, minSalePrice = 80m, reorderLevel = 0 },
            },
            Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await BodyAsync(response);

        return (body.GetProperty("id").GetInt32(), body.GetProperty("variants")[0].GetProperty("id").GetInt32());
    }

    private static async Task<int> VariantAsync(HttpClient client, string name) =>
        (await ProductAsync(client, name)).Variant;

    private static async Task<JsonElement> SearchAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync($"{Variants}/search{query}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await BodyAsync(response);
    }

    private static List<string?> NamesOf(JsonElement page) =>
        page.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("displayName").GetString())
            .ToList();

    private async Task SetCostAsync(int variantId, decimal cost)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await context.ProductVariants.SingleAsync(variant => variant.Id == variantId, Token))
            .LastPurchaseCost = cost;
        await context.SaveChangesAsync(Token);
    }
}
