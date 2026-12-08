using System.Net;
using System.Net.Http.Json;
using Elmahata.Domain.Inventory;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The endpoints that save a count and post it.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockCountPostingEndpointsTests : StockCountTestBase
{
    private const string Counts = "/api/v1/stock-counts";

    public StockCountPostingEndpointsTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task A_count_goes_from_start_to_posted_through_the_endpoints()
    {
        using var owner = await OwnerAsync();
        var cover = await AddVariantAsync("Cover");
        var cable = await AddVariantAsync("Cable");
        await StockAsync(Main, cover, goods: 10);
        await StockAsync(Main, cable, goods: 4);
        var id = await StartAsync(owner);

        using var saved = await SendAsync(owner, HttpMethod.Put, $"{Counts}/{Text(id)}/lines", new
        {
            lines = new object[]
            {
                new { variantId = cover, countedQuantity = 7, reason = "broken" },
                new { variantId = cable, countedQuantity = 4 },
            },
        });
        using var details = await owner.GetAsync($"{Counts}/{Text(id)}", Token);
        using var posted = await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null);
        using var after = await owner.GetAsync($"{Counts}/{Text(id)}", Token);

        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var progress = await BodyAsync(saved);
        progress.GetProperty("countedLines").GetInt32().ShouldBe(2);
        progress.GetProperty("totalLines").GetInt32().ShouldBe(2);
        progress.GetProperty("lines").GetArrayLength().ShouldBe(2);
        var lines = (await BodyAsync(details)).GetProperty("lines").EnumerateArray().ToList();
        var coverLine = lines.Single(line => line.GetProperty("variantId").GetInt32() == cover);
        coverLine.GetProperty("countedQuantity").GetInt32().ShouldBe(7);
        coverLine.GetProperty("difference").GetInt32().ShouldBe(-3);
        coverLine.GetProperty("reason").GetString().ShouldBe("broken");
        posted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await BodyAsync(posted);
        result.GetProperty("count").GetProperty("status").GetString().ShouldBe("Posted");
        result.GetProperty("linesWithDifference").GetInt32().ShouldBe(1);
        result.GetProperty("movements").GetInt32().ShouldBe(1);
        result.GetProperty("unitsWrittenOff").GetInt32().ShouldBe(0);
        (await BodyAsync(after)).GetProperty("count").GetProperty("status").GetString().ShouldBe("Posted");
        (await GoodsAsync(cover, Main)).ShouldBe(7);
        using var ledger = await owner.GetAsync($"/api/v1/stock/movements?variantId={Text(cover)}&type=stocktakeOut", Token);
        (await BodyAsync(ledger)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task The_serial_numbers_of_a_scan_come_in_the_request()
    {
        using var owner = await OwnerAsync();
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1", "SN-2");
        var id = await StartAsync(owner);

        using var saved = await SendAsync(owner, HttpMethod.Put, $"{Counts}/{Text(id)}/lines", new
        {
            lines = new object[] { new { variantId = phone, serials = new[] { "SN-1" }, reason = "one missing" } },
        });
        using var unknown = await SendAsync(owner, HttpMethod.Put, $"{Counts}/{Text(id)}/lines", new
        {
            lines = new object[] { new { variantId = phone, serials = new[] { "SN-NOPE" } } },
        });
        using var posted = await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null);

        saved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var line = (await BodyAsync(saved)).GetProperty("lines").EnumerateArray().Single();
        line.GetProperty("countedQuantity").GetInt32().ShouldBe(1);
        line.GetProperty("scannedUnits").GetInt32().ShouldBe(1);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        posted.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(posted)).GetProperty("unitsWrittenOff").GetInt32().ShouldBe(1);
        (await UnitAsync("SN-2")).Status.ShouldBe(ProductUnitStatus.WrittenOff);
    }

    [Fact]
    public async Task The_refusals_have_their_status_and_code()
    {
        using var owner = await OwnerAsync();
        var cover = await AddVariantAsync("Cover");
        var phone = await AddVariantAsync("Phone", serialTracked: true);
        await StockAsync(Main, cover, goods: 5);
        await RegisterUnitsAsync(Main, phone, StockLocation.Goods, "SN-1");
        var id = await StartAsync(owner);
        var lines = $"{Counts}/{Text(id)}/lines";

        using var incomplete = await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null);
        using var noReason = await SendAsync(owner, HttpMethod.Put, lines, new
        {
            lines = new object[] { new { variantId = cover, countedQuantity = 4 }, new { variantId = phone, serials = new[] { "SN-1" } } },
        });
        using var noReasonPost = await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null);
        using var empty = await SendAsync(owner, HttpMethod.Put, lines, new { lines = Array.Empty<object>() });
        using var noBody = await SendAsync(owner, HttpMethod.Put, lines, new { });
        using var duplicate = await SendAsync(owner, HttpMethod.Put, lines, new
        {
            lines = new object[] { new { variantId = cover, countedQuantity = 1 }, new { variantId = cover, countedQuantity = 2 } },
        });
        using var badVariant = await SendAsync(owner, HttpMethod.Put, lines, new
        {
            lines = new object[] { new { variantId = 0, countedQuantity = 1 } },
        });
        using var longReason = await SendAsync(owner, HttpMethod.Put, lines, new
        {
            lines = new object[] { new { variantId = cover, countedQuantity = 1, reason = new string('x', 301) } },
        });
        using var outside = await SendAsync(owner, HttpMethod.Put, lines, new
        {
            lines = new object[] { new { variantId = 9999, countedQuantity = 1 } },
        });
        using var missing = await SendAsync(owner, HttpMethod.Put, $"{Counts}/9999/lines", new
        {
            lines = new object[] { new { variantId = cover, countedQuantity = 1 } },
        });
        using var missingPost = await SendAsync(owner, HttpMethod.Post, $"{Counts}/9999/post", null);

        incomplete.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(incomplete)).ShouldBe("count_incomplete");
        noReason.StatusCode.ShouldBe(HttpStatusCode.OK);
        noReasonPost.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(noReasonPost)).ShouldBe("reason_required");
        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        noBody.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        badVariant.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        longReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        outside.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missingPost.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await GoodsAsync(cover, Main)).ShouldBe(5);
    }

    [Fact]
    public async Task A_second_post_and_an_entry_after_posting_are_409()
    {
        using var owner = await OwnerAsync();
        var cover = await AddVariantAsync("Cover");
        var id = await StartAsync(owner);
        (await SendAsync(owner, HttpMethod.Put, $"{Counts}/{Text(id)}/lines", new
        {
            lines = new object[] { new { variantId = cover, countedQuantity = 0 } },
        })).Dispose();
        (await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null)).Dispose();

        using var again = await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null);
        using var entry = await SendAsync(owner, HttpMethod.Put, $"{Counts}/{Text(id)}/lines", new
        {
            lines = new object[] { new { variantId = cover, countedQuantity = 1 } },
        });

        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(again)).ShouldBe("count_not_open");
        entry.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(entry)).ShouldBe("count_not_open");
    }

    [Fact]
    public async Task Entering_and_posting_need_an_idempotency_key_and_a_repeat_posts_once()
    {
        using var owner = await OwnerAsync();
        var cover = await AddVariantAsync("Cover");
        await StockAsync(Main, cover, goods: 5);
        var id = await StartAsync(owner);
        var body = new { lines = new object[] { new { variantId = cover, countedQuantity = 4, reason = "lost" } } };

        using var enterWithout = await SendAsync(owner, HttpMethod.Put, $"{Counts}/{Text(id)}/lines", body, key: null);
        using var enter = await SendAsync(owner, HttpMethod.Put, $"{Counts}/{Text(id)}/lines", body);
        using var postWithout = await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null, key: null);
        using var first = await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null, key: "post-1");
        using var repeat = await SendAsync(owner, HttpMethod.Post, $"{Counts}/{Text(id)}/post", null, key: "post-1");

        enterWithout.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await CodeAsync(enterWithout)).ShouldBe("idempotency_key_required");
        enter.StatusCode.ShouldBe(HttpStatusCode.OK);
        postWithout.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        repeat.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await MovementsAsync(cover, StockMovementType.StocktakeOut)).Count.ShouldBe(1);
        (await GoodsAsync(cover, Main)).ShouldBe(4);
    }

    [Fact]
    public async Task Entering_needs_create_and_posting_needs_approve()
    {
        await PrepareAsync();
        var cover = await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        using var none = ClientOf(await AddBranchStaffAsync(Main));
        using var viewOnly = ClientOf(await AddBranchStaffAsync(Main, "Stocktake.View"));
        using var createOnly = ClientOf(await AddBranchStaffAsync(Main, "Stocktake.Create"));
        using var approveOnly = ClientOf(await AddBranchStaffAsync(Main, "Stocktake.Approve"));
        using var anonymous = Factory.CreateClient();
        var url = $"{Counts}/{Text(started.Id)}";
        var body = new { lines = new object[] { new { variantId = cover, countedQuantity = 0 } } };

        foreach (var client in new[] { none, viewOnly, approveOnly })
        {
            using var enter = await SendAsync(client, HttpMethod.Put, $"{url}/lines", body);
            enter.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        foreach (var client in new[] { none, viewOnly, createOnly })
        {
            using var post = await SendAsync(client, HttpMethod.Post, $"{url}/post", null);
            post.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }

        using var anonymousEnter = await SendAsync(anonymous, HttpMethod.Put, $"{url}/lines", body);
        using var anonymousPost = await SendAsync(anonymous, HttpMethod.Post, $"{url}/post", null);
        using var entered = await SendAsync(createOnly, HttpMethod.Put, $"{url}/lines", body);
        using var posted = await SendAsync(approveOnly, HttpMethod.Post, $"{url}/post", null);
        anonymousEnter.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        anonymousPost.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        entered.StatusCode.ShouldBe(HttpStatusCode.OK);
        posted.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Someone_in_another_branch_cannot_enter_or_post_for_this_one()
    {
        await PrepareAsync();
        var other = await AddBranchAsync("Other");
        var cover = await AddVariantAsync("Cover");
        var started = await StartOkAsync(Full(Main));
        using var staff = ClientOf(await AddBranchStaffAsync(other, "Stocktake.Create", "Stocktake.Approve"));
        var url = $"{Counts}/{Text(started.Id)}";

        using var enter = await SendAsync(staff, HttpMethod.Put, $"{url}/lines", new
        {
            lines = new object[] { new { variantId = cover, countedQuantity = 0 } },
        });
        using var post = await SendAsync(staff, HttpMethod.Post, $"{url}/post", null);

        enter.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        post.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CountAsync(started.Id)).Status.ShouldBe(StockCountStatus.Counting);
        (await LinesAsync(started.Id)).Single().CountedQuantity.ShouldBeNull();
    }

    private async Task<HttpClient> OwnerAsync()
    {
        await PrepareAsync();

        return ClientOf(await ReadyOwnerAsync());
    }

    private async Task<int> StartAsync(HttpClient client)
    {
        using var response = await SendAsync(client, HttpMethod.Post, Counts, new { location = "Goods", scope = "Full" });
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string url,
        object? body,
        string? key = "default")
    {
        using var request = new HttpRequestMessage(method, new Uri(url, UriKind.Relative));

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation("Idempotency-Key", key == "default" ? Guid.NewGuid().ToString() : key);
        }

        return await client.SendAsync(request, Token);
    }
}
