using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Products and their variants. The seeded database already has four attributes.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ProductTests : CatalogTestBase
{
    private const string Products = "/api/v1/products";
    private const string Variants = "/api/v1/variants";
    private const string Attributes = "/api/v1/variant-attributes";
    private const string AttributeValues = "/api/v1/variant-attribute-values";
    private const string Categories = "/api/v1/categories";

    public ProductTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Product_without_attributes_gets_a_default_variant_named_after_it()
    {
        using var client = await OwnerClientAsync();

        using var response = await CreateProductAsync(client, "Charger");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var product = await BodyAsync(response);
        product.GetProperty("options").GetArrayLength().ShouldBe(0);
        var variant = product.GetProperty("variants").EnumerateArray().ShouldHaveSingleItem();
        variant.GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        variant.GetProperty("displayName").GetString().ShouldBe("Charger");
        variant.GetProperty("salePrice").GetDecimal().ShouldBe(100m);
        await using var scope = CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ProductVariants.SingleAsync(Token);
        stored.AttributesKey.ShouldBe(string.Empty);
        stored.SearchText.ShouldBe("charger");
        (await RecordsAsync(ActivityActions.ProductCreated)).ShouldHaveSingleItem();
        (await RecordsAsync(ActivityActions.ProductVariantCreated)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Variant_is_named_with_its_values_in_the_order_of_the_attributes()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var model = await AttributeAsync(client, "Phone");
        var black = await ValueAsync(client, color, "Black");
        var phone = await ValueAsync(client, model, "iPhone 15");

        using var response = await CreateProductAsync(
            client,
            "Cover",
            attributeIds: [model, color],
            valueIds: [black, phone]);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var product = await BodyAsync(response);
        product.GetProperty("options").EnumerateArray()
            .Select(option => option.GetProperty("attributeId").GetInt32())
            .ShouldBe(new[] { model, color });
        var variant = product.GetProperty("variants").EnumerateArray().ShouldHaveSingleItem();
        variant.GetProperty("displayName").GetString().ShouldBe("Cover - iPhone 15 - Black");
        variant.GetProperty("values").EnumerateArray()
            .Select(value => value.GetProperty("value").GetString())
            .ShouldBe(new[] { "iPhone 15", "Black" });
        await using var scope = CreateScope();
        var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ProductVariants.SingleAsync(Token);
        stored.AttributesKey.ShouldBe(AttributesKey.Build([(model, phone), (color, black)]));
        stored.SearchText.ShouldBe("cover - iphone 15 - black");
    }

    [Fact]
    public async Task Values_must_be_one_for_each_attribute_of_the_product()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var size = await AttributeAsync(client, "Dimension");
        var black = await ValueAsync(client, color, "Black");
        var white = await ValueAsync(client, color, "White");
        var large = await ValueAsync(client, size, "Large");

        using var none = await CreateProductAsync(client, "A", attributeIds: [color], valueIds: []);
        using var twoOfOne = await CreateProductAsync(client, "B", attributeIds: [color], valueIds: [black, white]);
        using var otherAttribute = await CreateProductAsync(client, "C", attributeIds: [color], valueIds: [large]);
        using var unknown = await CreateProductAsync(client, "D", attributeIds: [color], valueIds: [999_999]);
        using var withoutAttributes = await CreateProductAsync(client, "E", attributeIds: [], valueIds: [black]);

        none.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        twoOfOne.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        otherAttribute.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        withoutAttributes.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await ListAsync(client, string.Empty)).GetProperty("totalCount").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task New_use_needs_an_active_attribute_and_value()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var size = await AttributeAsync(client, "Dimension");
        var black = await ValueAsync(client, color, "Black");
        var large = await ValueAsync(client, size, "Large");
        using var valueOff = await client.PutAsJsonAsync(
            $"{AttributeValues}/{Text(black)}",
            new { value = "Black", isActive = false },
            Token);
        using var attributeOff = await client.PutAsJsonAsync(
            $"{Attributes}/{Text(size)}",
            new { name = "Dimension", isActive = false },
            Token);

        using var inactiveValue = await CreateProductAsync(client, "A", attributeIds: [color], valueIds: [black]);
        using var inactiveAttribute = await CreateProductAsync(client, "B", attributeIds: [size], valueIds: [large]);

        valueOff.StatusCode.ShouldBe(HttpStatusCode.OK);
        attributeOff.StatusCode.ShouldBe(HttpStatusCode.OK);
        inactiveValue.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        inactiveAttribute.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Keeping_a_value_that_was_deactivated_later_is_fine()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var black = await ValueAsync(client, color, "Black");
        var white = await ValueAsync(client, color, "White");
        var product = await ProductIdAsync(client, "Cover", attributeIds: [color], valueIds: [black]);
        var variant = await DefaultVariantIdAsync(client, product);
        using var off = await client.PutAsJsonAsync(
            $"{AttributeValues}/{Text(black)}",
            new { value = "Black", isActive = false },
            Token);

        using var kept = await PutVariantAsync(client, variant, [black], reorderLevel: 3);
        using var moved = await PutVariantAsync(client, variant, [white]);
        using var back = await PutVariantAsync(client, variant, [black]);

        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        kept.StatusCode.ShouldBe(HttpStatusCode.OK);
        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        back.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_product_has_at_most_six_attributes_and_none_twice()
    {
        using var client = await OwnerClientAsync();
        var ids = new List<int>();
        var valueIds = new List<int>();

        for (var index = 0; index < 7; index++)
        {
            var attribute = await AttributeAsync(client, $"Attribute {Text(index)}");
            ids.Add(attribute);
            valueIds.Add(await ValueAsync(client, attribute, "Value"));
        }

        using var seven = await CreateProductAsync(client, "A", ids.ToArray(), valueIds.ToArray());
        using var six = await CreateProductAsync(client, "B", ids.Take(6).ToArray(), valueIds.Take(6).ToArray());
        using var repeated = await CreateProductAsync(
            client,
            "C",
            attributeIds: [ids[0], ids[0]],
            valueIds: [valueIds[0], valueIds[0]]);
        using var unknown = await CreateProductAsync(client, "D", attributeIds: [999_999], valueIds: [valueIds[0]]);

        seven.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        six.StatusCode.ShouldBe(HttpStatusCode.Created);
        repeated.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Prices_are_checked()
    {
        using var client = await OwnerClientAsync();

        using var minAbove = await CreateProductAsync(client, "A", sale: 100m, min: 101m);
        using var negative = await CreateProductAsync(client, "B", sale: -1m, min: 0m);
        using var fraction = await CreateProductAsync(client, "C", sale: 10.005m, min: 5m);
        using var equal = await CreateProductAsync(client, "D", sale: 100m, min: 100m);

        minAbove.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        negative.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        fraction.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        equal.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Adding_a_product_needs_the_permission_to_set_prices()
    {
        using var owner = await OwnerClientAsync();
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        await SetPermissionAsync(staff.Id, "Products.Create", PermissionEffect.Allow);
        using var client = ClientOf(staff);

        using var refused = await CreateProductAsync(client, "Charger");
        await SetPermissionAsync(staff.Id, "Products.ChangePrice", PermissionEffect.Allow);
        using var allowed = await CreateProductAsync(client, "Charger");

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        allowed.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await ListAsync(owner, string.Empty)).GetProperty("totalCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Category_and_brand_must_exist_and_be_active_unless_the_product_already_has_them()
    {
        using var client = await OwnerClientAsync();
        var brand = await AddBrandAsync(isActive: true);
        var retired = await AddBrandAsync(isActive: false);

        using var noCategory = await CreateProductAsync(client, "A", categoryId: 999_999);
        using var retiredBrand = await CreateProductAsync(client, "B", brandId: retired);
        using var created = await CreateProductAsync(client, "C", brandId: brand);
        var id = (await BodyAsync(created)).GetProperty("id").GetInt32();
        await SetBrandActiveAsync(brand, isActive: false);
        using var unchanged = await PutProductAsync(client, id, "C", brandId: brand);
        using var moved = await PutProductAsync(client, id, "C", brandId: retired);

        noCategory.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        retiredBrand.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        unchanged.StatusCode.ShouldBe(HttpStatusCode.OK);
        moved.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var product = await BodyAsync(unchanged);
        product.GetProperty("brandName").GetString().ShouldBe("Brand");
    }

    [Fact]
    public async Task Policy_details_are_kept_and_blank_text_is_left_empty()
    {
        using var client = await OwnerClientAsync();

        using var created = await client.PostAsJsonAsync(
            Products,
            new
            {
                name = "  Phone  ",
                description = "   ",
                isSerialTracked = true,
                returnAllowed = false,
                warrantyDays = 365,
                policyNotes = " no returns ",
                attributeIds = Array.Empty<int>(),
                variant = new { valueIds = Array.Empty<int>(), salePrice = 5000m, minSalePrice = 4800m, reorderLevel = 2 },
            },
            Token);

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var product = await BodyAsync(created);
        product.GetProperty("name").GetString().ShouldBe("Phone");
        product.GetProperty("description").ValueKind.ShouldBe(JsonValueKind.Null);
        product.GetProperty("isSerialTracked").GetBoolean().ShouldBeTrue();
        product.GetProperty("returnAllowed").GetBoolean().ShouldBeFalse();
        product.GetProperty("returnDays").ValueKind.ShouldBe(JsonValueKind.Null);
        product.GetProperty("warrantyDays").GetInt32().ShouldBe(365);
        product.GetProperty("policyNotes").GetString().ShouldBe("no returns");
        product.GetProperty("variants")[0].GetProperty("reorderLevel").GetInt32().ShouldBe(2);
        product.GetProperty("variants")[0].GetProperty("webPrice").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Renaming_a_product_renames_all_of_its_variants()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var black = await ValueAsync(client, color, "Black");
        var white = await ValueAsync(client, color, "White");
        var id = await ProductIdAsync(client, "Cover", attributeIds: [color], valueIds: [black]);
        using var added = await PostVariantAsync(client, id, [white]);

        using var renamed = await PutProductAsync(client, id, "غلاف أسود");

        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        renamed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(renamed)).GetProperty("variants").EnumerateArray()
            .Select(variant => variant.GetProperty("displayName").GetString())
            .ShouldBe(new[] { "غلاف أسود - Black", "غلاف أسود - White" });
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await context.Products.SingleAsync(Token)).SearchText.ShouldBe("غلاف اسود");
        (await context.ProductVariants.Select(variant => variant.SearchText).ToListAsync(Token))
            .ShouldAllBe(text => text.StartsWith("غلاف اسود - ", StringComparison.Ordinal));
        (await RecordsAsync(ActivityActions.ProductUpdated)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Product_edit_without_a_change_records_nothing_and_can_deactivate()
    {
        using var client = await OwnerClientAsync();
        var id = await ProductIdAsync(client, "Charger");

        using var same = await PutProductAsync(client, id, "Charger");
        (await RecordsAsync(ActivityActions.ProductUpdated)).ShouldBeEmpty();
        using var off = await PutProductAsync(client, id, "Charger", isActive: false);

        same.StatusCode.ShouldBe(HttpStatusCode.OK);
        off.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(off)).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        (await RecordsAsync(ActivityActions.ProductUpdated)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Serial_tracking_is_locked_once_the_stock_has_moved()
    {
        using var client = await OwnerClientAsync();
        var id = await ProductIdAsync(client, "Phone");
        using var turnedOn = await PutProductAsync(client, id, "Phone", isSerialTracked: true);
        await AddMovementAsync(await DefaultVariantIdAsync(client, id));

        using var turnedOff = await PutProductAsync(client, id, "Phone", isSerialTracked: false);
        using var unchanged = await PutProductAsync(client, id, "Phone", isSerialTracked: true);

        turnedOn.StatusCode.ShouldBe(HttpStatusCode.OK);
        turnedOff.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(turnedOff)).ShouldBe(ErrorCodes.SerialTrackingLocked);
        unchanged.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Variant_is_added_with_other_values_and_never_twice()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var size = await AttributeAsync(client, "Dimension");
        var black = await ValueAsync(client, color, "Black");
        var white = await ValueAsync(client, color, "White");
        var small = await ValueAsync(client, size, "Small");
        var id = await ProductIdAsync(client, "Cover", attributeIds: [color, size], valueIds: [black, small]);

        using var added = await PostVariantAsync(client, id, [small, white], salePrice: 120m, minSalePrice: 90m);
        using var again = await PostVariantAsync(client, id, [white, small]);
        using var defaultAgain = await PostVariantAsync(client, id, [small, black]);

        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        var variant = await BodyAsync(added);
        variant.GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        variant.GetProperty("displayName").GetString().ShouldBe("Cover - White - Small");
        variant.GetProperty("salePrice").GetDecimal().ShouldBe(120m);
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        defaultAgain.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(again)).ShouldBe(ErrorCodes.VariantAlreadyExists);
        (await RecordsAsync(ActivityActions.ProductVariantCreated)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Variant_needs_a_product_with_attributes()
    {
        using var client = await OwnerClientAsync();
        var id = await ProductIdAsync(client, "Charger");

        using var noOptions = await PostVariantAsync(client, id, []);
        using var noProduct = await PostVariantAsync(client, 999_999, []);

        noOptions.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(noOptions)).ShouldBe(ErrorCodes.ProductHasNoOptions);
        noProduct.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Variant_edit_replaces_values_prices_and_state()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var black = await ValueAsync(client, color, "Black");
        var white = await ValueAsync(client, color, "White");
        var red = await ValueAsync(client, color, "Red");
        var id = await ProductIdAsync(client, "Cover", attributeIds: [color], valueIds: [black]);
        var first = await DefaultVariantIdAsync(client, id);
        using var second = await PostVariantAsync(client, id, [white]);
        var secondId = (await BodyAsync(second)).GetProperty("id").GetInt32();

        using var changed = await PutVariantAsync(
            client,
            first,
            [red],
            salePrice: 150m,
            minSalePrice: 120m,
            webPrice: 140m,
            reorderLevel: 4,
            isActive: false);
        using var taken = await PutVariantAsync(client, secondId, [red]);
        using var same = await PutVariantAsync(client, secondId, [white]);

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var variant = await BodyAsync(changed);
        variant.GetProperty("displayName").GetString().ShouldBe("Cover - Red");
        variant.GetProperty("salePrice").GetDecimal().ShouldBe(150m);
        variant.GetProperty("minSalePrice").GetDecimal().ShouldBe(120m);
        variant.GetProperty("webPrice").GetDecimal().ShouldBe(140m);
        variant.GetProperty("reorderLevel").GetInt32().ShouldBe(4);
        variant.GetProperty("isActive").GetBoolean().ShouldBeFalse();
        variant.GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        variant.GetProperty("values")[0].GetProperty("valueId").GetInt32().ShouldBe(red);
        taken.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(taken)).ShouldBe(ErrorCodes.VariantAlreadyExists);
        same.StatusCode.ShouldBe(HttpStatusCode.OK);
        var records = await RecordsAsync(ActivityActions.ProductVariantUpdated);
        records.ShouldHaveSingleItem();
        records[0].OldValues!.ShouldContain("100");
        records[0].NewValues!.ShouldContain("150");
    }

    [Fact]
    public async Task Changing_a_price_needs_permission_and_keeping_it_does_not()
    {
        using var owner = await OwnerClientAsync();
        var id = await ProductIdAsync(owner, "Charger");
        var variant = await DefaultVariantIdAsync(owner, id);
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        await SetPermissionAsync(staff.Id, "Products.Update", PermissionEffect.Allow);
        using var client = ClientOf(staff);

        using var web = await PutVariantAsync(client, variant, [], webPrice: 90m, reorderLevel: 5);
        using var sale = await PutVariantAsync(client, variant, [], salePrice: 110m);
        using var min = await PutVariantAsync(client, variant, [], minSalePrice: 70m);
        await SetPermissionAsync(staff.Id, "Products.ChangePrice", PermissionEffect.Allow);
        using var allowed = await PutVariantAsync(client, variant, [], salePrice: 110m);

        web.StatusCode.ShouldBe(HttpStatusCode.OK);
        sale.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        min.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(allowed)).GetProperty("salePrice").GetDecimal().ShouldBe(110m);
    }

    [Fact]
    public async Task Cost_is_shown_only_to_who_may_see_it_and_cannot_be_written()
    {
        using var owner = await OwnerClientAsync();
        using var created = await owner.PostAsJsonAsync(
            Products,
            NewProduct("Charger", lastPurchaseCost: 55m),
            Token);
        var id = (await BodyAsync(created)).GetProperty("id").GetInt32();
        await SetCostAsync(55m);
        using var cashier = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));

        using var ownerRead = await owner.GetAsync($"{Products}/{Text(id)}", Token);
        using var cashierRead = await cashier.GetAsync($"{Products}/{Text(id)}", Token);

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(ownerRead)).GetProperty("variants")[0].GetProperty("lastPurchaseCost").GetDecimal()
            .ShouldBe(55m);
        cashierRead.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(cashierRead)).GetProperty("variants")[0].GetProperty("lastPurchaseCost").ValueKind
            .ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Cost_written_in_a_request_is_ignored()
    {
        using var client = await OwnerClientAsync();

        using var created = await client.PostAsJsonAsync(
            Products,
            NewProduct("Charger", lastPurchaseCost: 55m),
            Token);

        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        await using var scope = CreateScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ProductVariants.SingleAsync(Token)).LastPurchaseCost.ShouldBeNull();
    }

    [Fact]
    public async Task Attributes_change_while_the_product_has_one_variant()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var size = await AttributeAsync(client, "Dimension");
        var black = await ValueAsync(client, color, "Black");
        var small = await ValueAsync(client, size, "Small");
        var white = await ValueAsync(client, color, "White");
        var id = await ProductIdAsync(client, "Cover");

        using var added = await PutOptionsAsync(client, id, [color], [black]);
        using var swapped = await PutOptionsAsync(client, id, [size, color], [black, small]);
        using var removed = await PutOptionsAsync(client, id, [], []);
        using var mismatch = await PutOptionsAsync(client, id, [color], []);
        using var again = await PutOptionsAsync(client, id, [color], [black]);
        using var second = await PostVariantAsync(client, id, [white]);
        using var locked = await PutOptionsAsync(client, id, [size], [small]);

        added.StatusCode.ShouldBe(HttpStatusCode.OK);
        var product = await BodyAsync(added);
        product.GetProperty("options").EnumerateArray().ShouldHaveSingleItem();
        product.GetProperty("variants")[0].GetProperty("displayName").GetString().ShouldBe("Cover - Black");
        (await BodyAsync(swapped)).GetProperty("variants")[0].GetProperty("displayName").GetString()
            .ShouldBe("Cover - Small - Black");
        (await BodyAsync(removed)).GetProperty("variants")[0].GetProperty("displayName").GetString()
            .ShouldBe("Cover");
        mismatch.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        locked.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(locked)).ShouldBe(ErrorCodes.ProductHasManyVariants);
        await using var scope = CreateScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ProductOptions.CountAsync(Token)).ShouldBe(1);
        (await RecordsAsync(ActivityActions.ProductOptionsChanged)).Count.ShouldBe(4);
    }

    [Fact]
    public async Task Renaming_a_value_renames_the_variants_that_use_it()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var black = await ValueAsync(client, color, "Black");
        var white = await ValueAsync(client, color, "White");
        var id = await ProductIdAsync(client, "Cover", attributeIds: [color], valueIds: [black]);
        using var other = await PostVariantAsync(client, id, [white]);

        using var renamed = await client.PutAsJsonAsync(
            $"{AttributeValues}/{Text(black)}",
            new { value = "Jet Black", isActive = true },
            Token);

        renamed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var product = await client.GetAsync($"{Products}/{Text(id)}", Token);
        (await BodyAsync(product)).GetProperty("variants").EnumerateArray()
            .Select(variant => variant.GetProperty("displayName").GetString())
            .ShouldBe(new[] { "Cover - Jet Black", "Cover - White" });
        await using var scope = CreateScope();
        (await scope.ServiceProvider.GetRequiredService<AppDbContext>().ProductVariants
            .Select(variant => variant.SearchText).ToListAsync(Token))
            .ShouldBe(new[] { "cover - jet black", "cover - white" }, ignoreOrder: true);
    }

    [Fact]
    public async Task The_name_of_a_variant_with_its_values_cannot_pass_300_characters()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var tooLong = await ValueAsync(client, color, new string('v', 98));
        var fits = await ValueAsync(client, color, new string('w', 97));
        var name = new string('n', 200);

        using var refused = await CreateProductAsync(client, name, attributeIds: [color], valueIds: [tooLong]);
        var id = await ProductIdAsync(client, name, attributeIds: [color], valueIds: [fits]);
        using var renamed = await client.PutAsJsonAsync(
            $"{AttributeValues}/{Text(fits)}",
            new { value = new string('w', 98), isActive = true },
            Token);

        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        renamed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var product = await client.GetAsync($"{Products}/{Text(id)}", Token);
        (await BodyAsync(product)).GetProperty("variants")[0].GetProperty("values")[0].GetProperty("value")
            .GetString().ShouldBe(new string('w', 97));
    }

    [Fact]
    public async Task Products_are_listed_with_search_filters_and_pages()
    {
        using var client = await OwnerClientAsync();
        var color = await AttributeAsync(client, "Tone");
        var black = await ValueAsync(client, color, "Black");
        var white = await ValueAsync(client, color, "White");
        var phones = await CategoryAsync(client, "Phones", parentId: null);
        var cases = await CategoryAsync(client, "Cases", parentId: phones);
        var chargers = await CategoryAsync(client, "Chargers", parentId: null);
        var brand = await AddBrandAsync(isActive: true);
        var coverId = await ProductIdAsync(
            client,
            "iPhone Cover",
            attributeIds: [color],
            valueIds: [black],
            categoryId: cases,
            brandId: brand);
        using var white150 = await PostVariantAsync(client, coverId, [white], salePrice: 150m, minSalePrice: 100m);
        await ProductIdAsync(client, "Charger", sale: 300m, min: 250m, categoryId: chargers);
        var cableId = await ProductIdAsync(client, "Cable", sale: 50m, min: 40m);
        using var off = await PutProductAsync(client, cableId, "Cable", isActive: false);

        white150.StatusCode.ShouldBe(HttpStatusCode.Created);
        off.StatusCode.ShouldBe(HttpStatusCode.OK);

        var all = await ListAsync(client, string.Empty);
        var words = await ListAsync(client, "?search=iphone%20white");
        var normalized = await ListAsync(client, "?search=COVER");
        var fromPrice = await ListAsync(client, "?minPrice=120");
        var toPrice = await ListAsync(client, "?maxPrice=60");
        var inside = await ListAsync(client, "?minPrice=110&maxPrice=140");
        var inactive = await ListAsync(client, "?isActive=false");
        var tree = await ListAsync(client, $"?categoryId={Text(phones)}");
        var byBrand = await ListAsync(client, $"?brandId={Text(brand)}");
        var second = await ListAsync(client, "?page=2&pageSize=2");

        NamesOf(all).ShouldBe(new[] { "Cable", "Charger", "iPhone Cover" });
        NamesOf(words).ShouldBe(new[] { "iPhone Cover" });
        NamesOf(normalized).ShouldBe(new[] { "iPhone Cover" });
        NamesOf(fromPrice).ShouldBe(new[] { "Charger", "iPhone Cover" });
        NamesOf(toPrice).ShouldBe(new[] { "Cable" });
        NamesOf(inside).ShouldBeEmpty();
        NamesOf(inactive).ShouldBe(new[] { "Cable" });
        NamesOf(tree).ShouldBe(new[] { "iPhone Cover" });
        NamesOf(byBrand).ShouldBe(new[] { "iPhone Cover" });
        second.GetProperty("totalCount").GetInt32().ShouldBe(3);
        NamesOf(second).ShouldBe(new[] { "iPhone Cover" });
        var cover = tree.GetProperty("items")[0];
        cover.GetProperty("variantCount").GetInt32().ShouldBe(2);
        cover.GetProperty("minPrice").GetDecimal().ShouldBe(100m);
        cover.GetProperty("maxPrice").GetDecimal().ShouldBe(150m);
        cover.GetProperty("categoryName").GetString().ShouldBe("Cases");
        cover.GetProperty("brandName").GetString().ShouldBe("Brand");
    }

    [Fact]
    public async Task Unknown_product_or_variant_is_not_found_and_bad_input_is_refused()
    {
        using var client = await OwnerClientAsync();

        using var read = await client.GetAsync($"{Products}/999999", Token);
        using var product = await PutProductAsync(client, 999_999, "A");
        using var options = await PutOptionsAsync(client, 999_999, [], []);
        using var variant = await PutVariantAsync(client, 999_999, []);
        using var unnamed = await client.PostAsJsonAsync(Products, NewProduct("  "), Token);
        using var badPage = await client.GetAsync($"{Products}?pageSize=1000", Token);

        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        product.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        options.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        variant.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        unnamed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        badPage.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Staff_without_the_permissions_are_refused()
    {
        using var owner = await OwnerClientAsync();
        var id = await ProductIdAsync(owner, "Charger");
        var variant = await DefaultVariantIdAsync(owner, id);
        using var client = ClientOf(await AddStaffAsync(UserType.DesktopStaff));

        using var list = await client.GetAsync(Products, Token);
        using var read = await client.GetAsync($"{Products}/{Text(id)}", Token);
        using var created = await CreateProductAsync(client, "A");
        using var updated = await PutProductAsync(client, id, "A");
        using var options = await PutOptionsAsync(client, id, [], []);
        using var added = await PostVariantAsync(client, id, []);
        using var edited = await PutVariantAsync(client, variant, []);

        foreach (var response in new[] { list, read, created, updated, options, added, edited })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    private static object NewProduct(
        string name,
        IReadOnlyList<int>? attributeIds = null,
        IReadOnlyList<int>? valueIds = null,
        decimal sale = 100m,
        decimal min = 80m,
        int? categoryId = null,
        int? brandId = null,
        decimal? lastPurchaseCost = null) =>
        new
        {
            name,
            categoryId,
            brandId,
            isSerialTracked = false,
            returnAllowed = true,
            attributeIds = attributeIds ?? [],
            variant = new
            {
                valueIds = valueIds ?? [],
                salePrice = sale,
                minSalePrice = min,
                reorderLevel = 0,
                lastPurchaseCost,
            },
        };

    private static Task<HttpResponseMessage> CreateProductAsync(
        HttpClient client,
        string name,
        IReadOnlyList<int>? attributeIds = null,
        IReadOnlyList<int>? valueIds = null,
        decimal sale = 100m,
        decimal min = 80m,
        int? categoryId = null,
        int? brandId = null) =>
        client.PostAsJsonAsync(
            Products,
            NewProduct(name, attributeIds, valueIds, sale, min, categoryId, brandId),
            Token);

    private static async Task<int> ProductIdAsync(
        HttpClient client,
        string name,
        IReadOnlyList<int>? attributeIds = null,
        IReadOnlyList<int>? valueIds = null,
        decimal sale = 100m,
        decimal min = 80m,
        int? categoryId = null,
        int? brandId = null)
    {
        using var response = await CreateProductAsync(
            client,
            name,
            attributeIds,
            valueIds,
            sale,
            min,
            categoryId,
            brandId);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private static async Task<int> DefaultVariantIdAsync(HttpClient client, int productId)
    {
        using var response = await client.GetAsync($"{Products}/{Text(productId)}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (await BodyAsync(response)).GetProperty("variants")[0].GetProperty("id").GetInt32();
    }

    private static Task<HttpResponseMessage> PutProductAsync(
        HttpClient client,
        int id,
        string name,
        int? brandId = null,
        bool isSerialTracked = false,
        bool isActive = true) =>
        client.PutAsJsonAsync(
            $"{Products}/{Text(id)}",
            new { name, brandId, isSerialTracked, returnAllowed = true, isActive },
            Token);

    private static Task<HttpResponseMessage> PutOptionsAsync(
        HttpClient client,
        int id,
        IReadOnlyList<int> attributeIds,
        IReadOnlyList<int> valueIds) =>
        client.PutAsJsonAsync($"{Products}/{Text(id)}/options", new { attributeIds, valueIds }, Token);

    private static Task<HttpResponseMessage> PostVariantAsync(
        HttpClient client,
        int productId,
        IReadOnlyList<int> valueIds,
        decimal salePrice = 100m,
        decimal minSalePrice = 80m) =>
        client.PostAsJsonAsync(
            $"{Products}/{Text(productId)}/variants",
            new { valueIds, salePrice, minSalePrice, reorderLevel = 0 },
            Token);

    private static Task<HttpResponseMessage> PutVariantAsync(
        HttpClient client,
        int id,
        IReadOnlyList<int> valueIds,
        decimal salePrice = 100m,
        decimal minSalePrice = 80m,
        decimal? webPrice = null,
        int reorderLevel = 0,
        bool isActive = true) =>
        client.PutAsJsonAsync(
            $"{Variants}/{Text(id)}",
            new { valueIds, salePrice, minSalePrice, webPrice, reorderLevel, isActive },
            Token);

    private static async Task<JsonElement> ListAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync(Products + query, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await BodyAsync(response);
    }

    private static List<string?> NamesOf(JsonElement page) =>
        page.GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("name").GetString())
            .ToList();

    private static async Task<int> AttributeAsync(HttpClient client, string name)
    {
        using var response = await client.PostAsJsonAsync(Attributes, new { name }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private static async Task<int> ValueAsync(HttpClient client, int attributeId, string value)
    {
        using var response = await client.PostAsJsonAsync(
            $"{Attributes}/{Text(attributeId)}/values",
            new { value },
            Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private static async Task<int> CategoryAsync(HttpClient client, string name, int? parentId)
    {
        using var response = await client.PostAsJsonAsync(Categories, new { name, parentId }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private async Task<int> AddBrandAsync(bool isActive)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var brand = new Brand { Name = isActive ? "Brand" : "Retired brand", IsActive = isActive };
        context.Brands.Add(brand);
        await context.SaveChangesAsync(Token);

        return brand.Id;
    }

    private async Task SetBrandActiveAsync(int id, bool isActive)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await context.Brands.SingleAsync(brand => brand.Id == id, Token)).IsActive = isActive;
        await context.SaveChangesAsync(Token);
    }

    private async Task SetCostAsync(decimal cost)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await context.ProductVariants.SingleAsync(Token)).LastPurchaseCost = cost;
        await context.SaveChangesAsync(Token);
    }

    private async Task AddMovementAsync(int variantId)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branchId = await context.Branches.OrderBy(branch => branch.Id).Select(branch => branch.Id)
            .FirstAsync(Token);
        context.StockMovements.Add(new StockMovement
        {
            VariantId = variantId,
            BranchId = branchId,
            Location = StockLocation.Goods,
            Type = StockMovementType.OpeningBalance,
            QuantityChange = 1,
            QuantityAfter = 1,
            UnitCost = 10m,
        });
        await context.SaveChangesAsync(Token);
    }
}
