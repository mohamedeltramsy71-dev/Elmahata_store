using System.Net;
using System.Net.Http.Json;
using Elmahata.Domain.Inventory;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The endpoints of counting sessions: starting, reading and cancelling.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountEndpointsTests : StockCountTestBase
{
    private const string Counts = "/api/v1/stock-counts";

    public StockCountEndpointsTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Starting_gives_201_with_the_session_and_its_address()
    {
        using var owner = await OwnerAsync();
        await AddVariantAsync("Cover");

        using var response = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" });

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await BodyAsync(response);
        var id = body.GetProperty("id").GetInt32();
        response.Headers.Location!.ToString().ShouldEndWith($"{Counts}/{Text(id)}");
        body.GetProperty("number").GetString().ShouldBe("SC-000001");
        body.GetProperty("status").GetString().ShouldBe("Counting");
        body.GetProperty("scope").GetString().ShouldBe("Full");
        body.GetProperty("location").GetString().ShouldBe("Goods");
        body.GetProperty("lineCount").GetInt32().ShouldBe(1);
        body.GetProperty("branchId").GetInt32().ShouldBe(Main);
    }

    [Fact]
    public async Task Starting_needs_an_idempotency_key_and_a_repeat_returns_the_same_session()
    {
        using var owner = await OwnerAsync();
        await AddVariantAsync("Cover");

        using var missing = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" }, key: null);
        using var first = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" }, key: "count-1");
        using var repeat = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" }, key: "count-1");

        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(missing)).ShouldBe("idempotency_key_required");
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        repeat.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(repeat)).GetProperty("id").GetInt32()
            .ShouldBe((await BodyAsync(first)).GetProperty("id").GetInt32());
        (await CountsAsync()).ShouldBe(1);
    }

    [Fact]
    public async Task The_details_and_the_list_show_the_session_and_its_lines()
    {
        using var owner = await OwnerAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 4);
        using var started = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" });
        var id = (await BodyAsync(started)).GetProperty("id").GetInt32();

        using var details = await owner.GetAsync($"{Counts}/{Text(id)}", Token);
        using var list = await owner.GetAsync(Counts, Token);

        details.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(details);
        body.GetProperty("count").GetProperty("id").GetInt32().ShouldBe(id);
        var line = body.GetProperty("lines").EnumerateArray().Single();
        line.GetProperty("variantName").GetString().ShouldBe("Cover");
        line.GetProperty("systemQuantity").GetInt32().ShouldBe(4);
        line.GetProperty("countedQuantity").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        line.GetProperty("difference").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        line.GetProperty("isSerialTracked").GetBoolean().ShouldBeFalse();
        var page = await BodyAsync(list);
        page.GetProperty("totalCount").GetInt32().ShouldBe(1);
        page.GetProperty("items").EnumerateArray().Single().GetProperty("id").GetInt32().ShouldBe(id);
    }

    [Fact]
    public async Task A_session_that_does_not_exist_is_404()
    {
        using var owner = await OwnerAsync();

        using var response = await owner.GetAsync($"{Counts}/9999", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task A_second_open_count_of_the_same_place_is_409()
    {
        using var owner = await OwnerAsync();
        await AddVariantAsync("Cover");
        (await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" })).StatusCode.ShouldBe(HttpStatusCode.Created);

        using var again = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" });

        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(again)).ShouldBe("count_already_open");
    }

    [Fact]
    public async Task A_request_that_is_not_valid_is_400()
    {
        using var owner = await OwnerAsync();
        var cover = await AddVariantAsync("Cover");
        var requests = new object[]
        {
            new { location = "Goods", scope = "Bogus" },
            new { location = "Nowhere", scope = "Full" },
            new { location = "Goods", scope = "Category" },
            new { location = "Goods", scope = "Selected", variantIds = Array.Empty<int>() },
            new { location = "Goods", scope = "Full", variantIds = new[] { cover } },
            new { location = "Goods", scope = "Full", branchId = 0 },
            new { location = "Goods", scope = "Full", notes = new string('x', 501) },
        };

        foreach (var request in requests)
        {
            using var response = await PostAsync(owner, Counts, request);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        (await CountsAsync()).ShouldBe(0);
    }

    [Fact]
    public async Task A_category_and_a_chosen_count_start_from_the_endpoint()
    {
        using var owner = await OwnerAsync();
        var phones = await AddCategoryAsync("Phones");
        var phone = await AddVariantAsync("Phone", phones);
        await AddVariantAsync("Cover");

        using var category = await PostAsync(owner, Counts, new { location = "Goods", scope = "Category", categoryId = phones });
        using var chosen = await PostAsync(owner, Counts, new { location = "Storage", scope = "Selected", variantIds = new[] { phone } });

        category.StatusCode.ShouldBe(HttpStatusCode.Created);
        var categoryBody = await BodyAsync(category);
        categoryBody.GetProperty("lineCount").GetInt32().ShouldBe(1);
        categoryBody.GetProperty("categoryId").GetInt32().ShouldBe(phones);
        chosen.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(chosen)).GetProperty("scope").GetString().ShouldBe("Selected");
    }

    [Fact]
    public async Task Cancelling_gives_the_cancelled_session_and_a_second_cancel_is_409()
    {
        using var owner = await OwnerAsync();
        await AddVariantAsync("Cover");
        using var started = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" });
        var id = (await BodyAsync(started)).GetProperty("id").GetInt32();

        using var cancelled = await PostAsync(owner, $"{Counts}/{Text(id)}/cancel", null);
        using var again = await PostAsync(owner, $"{Counts}/{Text(id)}/cancel", null);
        using var missing = await PostAsync(owner, $"{Counts}/9999/cancel", null);

        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(cancelled)).GetProperty("status").GetString().ShouldBe("Cancelled");
        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(again)).ShouldBe("count_not_open");
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cancelling_needs_an_idempotency_key()
    {
        using var owner = await OwnerAsync();
        await AddVariantAsync("Cover");
        using var started = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" });
        var id = (await BodyAsync(started)).GetProperty("id").GetInt32();

        using var response = await PostAsync(owner, $"{Counts}/{Text(id)}/cancel", null, key: null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CountAsync(id)).Status.ShouldBe(StockCountStatus.Counting);
    }

    [Fact]
    public async Task The_adjust_endpoint_refuses_a_frozen_variant_until_the_count_is_cancelled()
    {
        using var owner = await OwnerAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 10);
        using var started = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full" });
        var id = (await BodyAsync(started)).GetProperty("id").GetInt32();
        var adjust = new { variantId = cover, location = "goods", direction = "decrease", quantity = 1, reason = "broken" };

        using var frozen = await PostAsync(owner, "/api/v1/stock/adjust", adjust);
        (await PostAsync(owner, $"{Counts}/{Text(id)}/cancel", null)).Dispose();
        using var free = await PostAsync(owner, "/api/v1/stock/adjust", adjust);

        frozen.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(frozen)).ShouldBe("stock_frozen_by_count");
        free.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GoodsAsync(cover, Main)).ShouldBe(9);
    }

    [Fact]
    public async Task Every_endpoint_needs_its_permission()
    {
        await PrepareAsync();
        await AddVariantAsync("Cover");
        var none = ClientOf(await AddBranchStaffAsync(Main));
        var viewOnly = ClientOf(await AddBranchStaffAsync(Main, "Stocktake.View"));
        var createOnly = ClientOf(await AddBranchStaffAsync(Main, "Stocktake.Create"));
        using var anonymous = Factory.CreateClient();
        var body = new { location = "Goods", scope = "Full" };

        foreach (var client in new[] { none, viewOnly })
        {
            using var start = await PostAsync(client, Counts, body);
            using var cancel = await PostAsync(client, $"{Counts}/1/cancel", null);
            start.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            cancel.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        foreach (var client in new[] { none, createOnly })
        {
            using var list = await client.GetAsync(Counts, Token);
            using var details = await client.GetAsync($"{Counts}/1", Token);
            list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            details.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var created = await PostAsync(createOnly, Counts, body);
        using var listed = await viewOnly.GetAsync(Counts, Token);
        using var anonymousList = await anonymous.GetAsync(Counts, Token);
        using var anonymousStart = await PostAsync(anonymous, Counts, body);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        listed.StatusCode.ShouldBe(HttpStatusCode.OK);
        anonymousList.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        anonymousStart.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        none.Dispose();
        viewOnly.Dispose();
        createOnly.Dispose();
    }

    [Fact]
    public async Task Someone_in_one_branch_works_with_the_counts_of_that_branch_only()
    {
        using var owner = await OwnerAsync();
        var other = await AddBranchAsync("Other");
        await AddVariantAsync("Cover");
        using var mainStarted = await PostAsync(owner, Counts, new { location = "Goods", scope = "Full", branchId = Main });
        var mainId = (await BodyAsync(mainStarted)).GetProperty("id").GetInt32();
        using var staff = ClientOf(await AddBranchStaffAsync(other, "Stocktake.View", "Stocktake.Create"));

        using var own = await PostAsync(staff, Counts, new { location = "Goods", scope = "Full" });
        using var elsewhere = await PostAsync(staff, Counts, new { location = "Storage", scope = "Full", branchId = Main });
        using var list = await staff.GetAsync(Counts, Token);
        using var listElsewhere = await staff.GetAsync($"{Counts}?branchId={Text(Main)}", Token);
        using var details = await staff.GetAsync($"{Counts}/{Text(mainId)}", Token);
        using var cancel = await PostAsync(staff, $"{Counts}/{Text(mainId)}/cancel", null);

        own.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(own)).GetProperty("branchId").GetInt32().ShouldBe(other);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await BodyAsync(list)).GetProperty("items").EnumerateArray().Single().GetProperty("branchId").GetInt32().ShouldBe(other);
        listElsewhere.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        details.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        cancel.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CountAsync(mainId)).Status.ShouldBe(StockCountStatus.Counting);
    }

    private async Task<HttpClient> OwnerAsync()
    {
        await PrepareAsync();

        return ClientOf(await ReadyOwnerAsync());
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string url,
        object? body,
        string? key = "default")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Relative));

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation(
                "Idempotency-Key",
                key == "default" ? Guid.NewGuid().ToString() : key);
        }

        return await client.SendAsync(request, Token);
    }
}
