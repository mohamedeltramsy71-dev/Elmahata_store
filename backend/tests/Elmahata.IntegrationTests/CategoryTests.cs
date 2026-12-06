using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The category tree.</summary>
[Collection(DatabaseTestGroup.Name)]
public class CategoryTests : CatalogTestBase
{
    private const string Categories = "/api/v1/categories";

    public CategoryTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Created_categories_form_a_tree_with_paths_and_are_recorded()
    {
        using var client = await OwnerClientAsync();

        var phones = await CreateAsync(client, " Phones ");
        using var response = await PostAsync(client, "Android", phones);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var child = await BodyAsync(response);
        var id = child.GetProperty("id").GetInt32();
        child.GetProperty("path").GetString().ShouldBe($"/{Text(phones)}/{Text(id)}/");
        var root = (await TreeAsync(client)).EnumerateArray().ShouldHaveSingleItem();
        root.GetProperty("name").GetString().ShouldBe("Phones");
        root.GetProperty("children").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("id").GetInt32().ShouldBe(id);
        (await RecordsAsync(ActivityActions.CategoryCreated)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Tree_is_ordered_by_display_order_then_name()
    {
        using var client = await OwnerClientAsync();
        await CreateAsync(client, "B", displayOrder: 1);
        await CreateAsync(client, "C");
        await CreateAsync(client, "A", displayOrder: 1);

        var names = (await TreeAsync(client)).EnumerateArray()
            .Select(node => node.GetProperty("name").GetString())
            .ToList();

        names.ShouldBe(new[] { "C", "A", "B" });
    }

    [Fact]
    public async Task Name_is_unique_under_one_parent_only()
    {
        using var client = await OwnerClientAsync();
        var phones = await CreateAsync(client, "Phones");
        await CreateAsync(client, "Covers", phones);

        using var sameRoot = await PostAsync(client, "Phones");
        using var sameChild = await PostAsync(client, "Covers", phones);
        using var elsewhere = await PostAsync(client, "Covers");

        sameRoot.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(sameRoot)).ShouldBe(ErrorCodes.CategoryNameTaken);
        sameChild.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task A_fourth_level_is_refused()
    {
        using var client = await OwnerClientAsync();
        var first = await CreateAsync(client, "1");
        var second = await CreateAsync(client, "2", first);
        var third = await CreateAsync(client, "3", second);

        using var response = await PostAsync(client, "4", third);

        await ShouldRefuseParentAsync(response);
    }

    [Fact]
    public async Task Moving_a_category_moves_the_paths_under_it()
    {
        using var client = await OwnerClientAsync();
        var phones = await CreateAsync(client, "Phones");
        var covers = await CreateAsync(client, "Covers");
        var leather = await CreateAsync(client, "Leather", covers);

        using var response = await PutAsync(client, covers, "Covers", phones);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetProperty("path").GetString()
            .ShouldBe($"/{Text(phones)}/{Text(covers)}/");
        using var child = await PutAsync(client, leather, "Leather", covers, displayOrder: 1);
        (await BodyAsync(child)).GetProperty("path").GetString()
            .ShouldBe($"/{Text(phones)}/{Text(covers)}/{Text(leather)}/");
        (await RecordsAsync(ActivityActions.CategoryUpdated)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Category_cannot_move_under_itself_or_its_children()
    {
        using var client = await OwnerClientAsync();
        var phones = await CreateAsync(client, "Phones");
        var android = await CreateAsync(client, "Android", phones);

        using var itself = await PutAsync(client, phones, "Phones", phones);
        using var below = await PutAsync(client, phones, "Phones", android);

        await ShouldRefuseParentAsync(itself);
        await ShouldRefuseParentAsync(below);
    }

    [Fact]
    public async Task Move_that_would_push_a_child_to_a_fourth_level_is_refused()
    {
        using var client = await OwnerClientAsync();
        var first = await CreateAsync(client, "1");
        var second = await CreateAsync(client, "2", first);
        var other = await CreateAsync(client, "Other");
        await CreateAsync(client, "Under other", other);

        using var response = await PutAsync(client, other, "Other", second);

        await ShouldRefuseParentAsync(response);
    }

    [Fact]
    public async Task Unknown_parent_is_refused()
    {
        using var client = await OwnerClientAsync();

        using var response = await PostAsync(client, "Phones", 999_999);

        await ShouldRefuseParentAsync(response);
    }

    [Fact]
    public async Task Deactivating_leaves_the_categories_under_it_active()
    {
        using var client = await OwnerClientAsync();
        var phones = await CreateAsync(client, "Phones");
        await CreateAsync(client, "Android", phones);

        using var response = await PutAsync(client, phones, "Phones", isActive: false);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var root = (await TreeAsync(client)).EnumerateArray().ShouldHaveSingleItem();
        root.GetProperty("isActive").GetBoolean().ShouldBeFalse();
        root.GetProperty("children")[0].GetProperty("isActive").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Edit_without_a_change_records_nothing()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Phones");

        using var response = await PutAsync(client, id, "Phones");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.CategoryUpdated)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Category_with_an_inactive_child_or_product_is_not_deleted()
    {
        using var client = await OwnerClientAsync();
        var parent = await CreateAsync(client, "Phones");
        var child = await CreateAsync(client, "Android", parent);
        using var deactivated = await PutAsync(client, child, "Android", parent, isActive: false);
        var used = await CreateAsync(client, "Covers");
        await AddProductAsync(categoryId: used, isActive: false);

        using var withChild = await DeleteAsync(client, parent);
        using var withProduct = await DeleteAsync(client, used);

        withChild.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(withChild)).ShouldBe(ErrorCodes.CategoryHasChildren);
        withProduct.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(withProduct)).ShouldBe(ErrorCodes.CategoryHasProducts);
    }

    [Fact]
    public async Task Deleted_category_leaves_the_tree_and_frees_its_name()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Phones");

        using var deleted = await DeleteAsync(client, id);
        using var again = await DeleteAsync(client, id);

        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await TreeAsync(client)).GetArrayLength().ShouldBe(0);
        await CreateAsync(client, "Phones");
        (await RecordsAsync(ActivityActions.CategoryDeleted)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Cashier_cannot_see_or_add_categories()
    {
        await SeedAsync();
        using var client = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));

        using var read = await client.GetAsync(Categories, Token);
        using var added = await PostAsync(client, "Phones");

        read.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        added.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task ShouldRefuseParentAsync(HttpResponseMessage response)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("errors")
            .TryGetProperty("parentId", out _).ShouldBeTrue();
    }

    private static async Task<JsonElement> TreeAsync(HttpClient client)
    {
        using var response = await client.GetAsync(Categories, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await BodyAsync(response);
    }

    private static Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string name,
        int? parentId = null,
        int displayOrder = 0) =>
        client.PostAsJsonAsync(Categories, new { name, parentId, displayOrder }, Token);

    private static Task<HttpResponseMessage> PutAsync(
        HttpClient client,
        int id,
        string name,
        int? parentId = null,
        int displayOrder = 0,
        bool isActive = true) =>
        client.PutAsJsonAsync(
            $"{Categories}/{Text(id)}",
            new { name, parentId, displayOrder, isActive },
            Token);

    private static Task<HttpResponseMessage> DeleteAsync(HttpClient client, int id) =>
        client.DeleteAsync($"{Categories}/{Text(id)}", Token);

    private static async Task<int> CreateAsync(
        HttpClient client,
        string name,
        int? parentId = null,
        int displayOrder = 0)
    {
        using var response = await PostAsync(client, name, parentId, displayOrder);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }
}
