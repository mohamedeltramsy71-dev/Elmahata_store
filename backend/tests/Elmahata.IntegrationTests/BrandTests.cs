using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Listing, adding, changing and deleting brands.</summary>
[Collection(DatabaseTestGroup.Name)]
public class BrandTests : CatalogTestBase
{
    private const string Brands = "/api/v1/brands";

    public BrandTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Brands_are_listed_by_name_in_pages_with_search()
    {
        using var client = await OwnerClientAsync();
        await CreateAsync(client, "Samsung");
        await CreateAsync(client, " Anker ");
        await CreateAsync(client, "Apple");

        using var paged = await client.GetAsync($"{Brands}?page=2&pageSize=2", Token);
        using var found = await client.GetAsync($"{Brands}?search=an", Token);

        var page = await BodyAsync(paged);
        page.GetProperty("totalCount").GetInt32().ShouldBe(3);
        page.GetProperty("items").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("name").GetString().ShouldBe("Samsung");
        (await BodyAsync(found)).GetProperty("items").EnumerateArray()
            .Select(item => item.GetProperty("name").GetString())
            .ShouldBe(new[] { "Anker" });
        (await RecordsAsync(ActivityActions.BrandCreated)).Count.ShouldBe(3);
    }

    [Fact]
    public async Task Name_is_unique()
    {
        using var client = await OwnerClientAsync();
        await CreateAsync(client, "Anker");
        var other = await CreateAsync(client, "Apple");

        using var created = await PostAsync(client, "anker");
        using var renamed = await PutAsync(client, other, "Anker");

        created.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        renamed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(created)).ShouldBe(ErrorCodes.BrandNameTaken);
        (await CodeAsync(renamed)).ShouldBe(ErrorCodes.BrandNameTaken);
    }

    [Fact]
    public async Task Edit_deactivates_and_is_recorded_only_when_something_changes()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Anker");

        using var unchanged = await PutAsync(client, id, "Anker");
        using var changed = await PutAsync(client, id, "Anker", isActive: false);

        unchanged.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(changed)).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        (await RecordsAsync(ActivityActions.BrandUpdated)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Brand_of_a_product_is_not_deleted()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Anker");
        await AddProductAsync(brandId: id, isActive: false);

        using var response = await client.DeleteAsync($"{Brands}/{Text(id)}", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.BrandInUse);
    }

    [Fact]
    public async Task Unused_brand_is_deleted_and_recorded()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Anker");

        using var deleted = await client.DeleteAsync($"{Brands}/{Text(id)}", Token);
        using var changed = await PutAsync(client, id, "Anker");

        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        changed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await RecordsAsync(ActivityActions.BrandDeleted)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Cashier_cannot_see_or_add_brands()
    {
        await SeedAsync();
        using var client = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));

        using var read = await client.GetAsync(Brands, Token);
        using var added = await PostAsync(client, "Anker");

        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        added.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string name) =>
        client.PostAsJsonAsync(Brands, new { name }, Token);

    private static Task<HttpResponseMessage> PutAsync(
        HttpClient client,
        int id,
        string name,
        bool isActive = true) =>
        client.PutAsJsonAsync($"{Brands}/{Text(id)}", new { name, isActive }, Token);

    private static async Task<int> CreateAsync(HttpClient client, string name)
    {
        using var response = await PostAsync(client, name);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }
}
