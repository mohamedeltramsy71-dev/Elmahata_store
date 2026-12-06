using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Attributes and their values. The seeded database already has four attributes.</summary>
[Collection(DatabaseTestGroup.Name)]
public class VariantAttributeTests : CatalogTestBase
{
    private const string Attributes = "/api/v1/variant-attributes";
    private const string Values = "/api/v1/variant-attribute-values";

    public VariantAttributeTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Attributes_are_listed_in_pages_with_search_and_their_values_in_order()
    {
        using var client = await OwnerClientAsync();
        var material = await CreateAsync(client, " Material ", displayOrder: 9);
        await AddValueAsync(client, material, "Silicone", displayOrder: 1);
        await AddValueAsync(client, material, "Leather", displayOrder: 1);
        await AddValueAsync(client, material, "Glass");

        var all = await ListAsync(client, "?page=2&pageSize=4");
        var found = await ListAsync(client, "?search=ater");

        all.GetProperty("totalCount").GetInt32().ShouldBe(5);
        all.GetProperty("items").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("name").GetString().ShouldBe("Material");
        var values = found.GetProperty("items").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("values").EnumerateArray()
            .Select(value => value.GetProperty("value").GetString())
            .ToList();
        values.ShouldBe(new[] { "Glass", "Leather", "Silicone" });
        (await RecordsAsync(ActivityActions.VariantAttributeCreated)).ShouldHaveSingleItem();
        (await RecordsAsync(ActivityActions.VariantAttributeValueCreated)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task Attribute_name_is_unique()
    {
        using var client = await OwnerClientAsync();
        var other = await CreateAsync(client, "Material");

        using var created = await client.PostAsJsonAsync(Attributes, new { name = "material" }, Token);
        using var renamed = await PutAsync(client, other, "اللون");

        created.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        renamed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(created)).ShouldBe(ErrorCodes.VariantAttributeNameTaken);
        (await CodeAsync(renamed)).ShouldBe(ErrorCodes.VariantAttributeNameTaken);
    }

    [Fact]
    public async Task Value_is_unique_within_its_attribute_only()
    {
        using var client = await OwnerClientAsync();
        var first = await CreateAsync(client, "First");
        var second = await CreateAsync(client, "Second");
        await AddValueAsync(client, first, "Black");
        var white = await AddValueAsync(client, first, "White");

        using var repeated = await PostValueAsync(client, first, "black");
        using var renamed = await PutValueAsync(client, white, "Black");
        using var elsewhere = await PostValueAsync(client, second, "Black");

        repeated.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(repeated)).ShouldBe(ErrorCodes.VariantAttributeValueTaken);
        renamed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Renaming_a_value_renews_its_search_text()
    {
        using var client = await OwnerClientAsync();
        var attribute = await CreateAsync(client, "Shade");
        var id = await AddValueAsync(client, attribute, "Dark");

        using var response = await PutValueAsync(client, id, "أسود");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        await using var scope = CreateScope();
        var value = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .VariantAttributeValues.SingleAsync(item => item.Id == id, Token);
        value.SearchText.ShouldBe("اسود");
    }

    [Fact]
    public async Task Deactivating_an_attribute_leaves_its_values_active()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Material");
        await AddValueAsync(client, id, "Glass");

        using var response = await PutAsync(client, id, "Material", isActive: false);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var attribute = await BodyAsync(response);
        attribute.GetProperty("isActive").GetBoolean().ShouldBeFalse();
        attribute.GetProperty("values")[0].GetProperty("isActive").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Edit_without_a_change_records_nothing()
    {
        using var client = await OwnerClientAsync();
        var attribute = await CreateAsync(client, "Material");
        var value = await AddValueAsync(client, attribute, "Glass");

        using var changed = await PutAsync(client, attribute, "Material");
        using var changedValue = await PutValueAsync(client, value, "Glass");

        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        changedValue.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.VariantAttributeUpdated)).ShouldBeEmpty();
        (await RecordsAsync(ActivityActions.VariantAttributeValueUpdated)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_attribute_or_value_is_not_found()
    {
        using var client = await OwnerClientAsync();

        using var attribute = await PutAsync(client, 999_999, "Material");
        using var added = await PostValueAsync(client, 999_999, "Glass");
        using var value = await PutValueAsync(client, 999_999, "Glass");

        attribute.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        added.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        value.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cashier_cannot_see_or_add_attributes()
    {
        await SeedAsync();
        using var client = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));

        using var read = await client.GetAsync(Attributes, Token);
        using var added = await client.PostAsJsonAsync(Attributes, new { name = "Material" }, Token);

        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        added.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<JsonElement> ListAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync(Attributes + query, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await BodyAsync(response);
    }

    private static async Task<int> CreateAsync(HttpClient client, string name, int displayOrder = 0)
    {
        using var response = await client.PostAsJsonAsync(Attributes, new { name, displayOrder }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private static Task<HttpResponseMessage> PutAsync(
        HttpClient client,
        int id,
        string name,
        bool isActive = true) =>
        client.PutAsJsonAsync($"{Attributes}/{Text(id)}", new { name, isActive }, Token);

    private static Task<HttpResponseMessage> PostValueAsync(
        HttpClient client,
        int attributeId,
        string value,
        int displayOrder = 0) =>
        client.PostAsJsonAsync(
            $"{Attributes}/{Text(attributeId)}/values",
            new { value, displayOrder },
            Token);

    private static Task<HttpResponseMessage> PutValueAsync(HttpClient client, int id, string value) =>
        client.PutAsJsonAsync($"{Values}/{Text(id)}", new { value, isActive = true }, Token);

    private static async Task<int> AddValueAsync(
        HttpClient client,
        int attributeId,
        string value,
        int displayOrder = 0)
    {
        using var response = await PostValueAsync(client, attributeId, value, displayOrder);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }
}
