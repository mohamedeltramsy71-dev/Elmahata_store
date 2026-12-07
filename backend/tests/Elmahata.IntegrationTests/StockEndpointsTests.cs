using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Stock;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The stock endpoints: reading by branch, the ledger, adjusting and transferring.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockEndpointsTests : CatalogTestBase
{
    private const string Products = "/api/v1/products";
    private const string Stock = "/api/v1/stock";

    public StockEndpointsTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task The_list_shows_what_the_branch_has_and_what_can_be_sold()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var charger = await VariantAsync(owner, "Charger");
        var cable = await VariantAsync(owner, "Cable");
        await VariantAsync(owner, "Never stocked");
        await StockAsync(main, charger, goods: 10, cost: 12m, storage: 4);
        await StockAsync(main, cable, goods: 3, cost: 5m);
        await ReserveAsync(main, charger, 6);

        using var response = await owner.GetAsync(Stock, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = await BodyAsync(response);
        page.GetProperty("totalCount").GetInt32().ShouldBe(2);
        var items = page.GetProperty("items").EnumerateArray().ToList();
        items.Select(item => item.GetProperty("variantName").GetString()).ShouldBe(new[] { "Cable", "Charger" });
        var first = items[1];
        first.GetProperty("goodsQuantity").GetInt32().ShouldBe(10);
        first.GetProperty("reservedQuantity").GetInt32().ShouldBe(6);
        first.GetProperty("availableQuantity").GetInt32().ShouldBe(4);
        first.GetProperty("storageQuantity").GetInt32().ShouldBe(4);
        first.GetProperty("averageCost").GetDecimal().ShouldBe(12m);
        first.GetProperty("companyCost").GetDecimal().ShouldBe(12m);
    }

    [Fact]
    public async Task The_list_can_be_searched()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        await StockAsync(main, await VariantAsync(owner, "Fast Charger"), 5, 1m);
        await StockAsync(main, await VariantAsync(owner, "Cable"), 5, 1m);

        using var response = await owner.GetAsync($"{Stock}?q=charger", Token);

        var items = (await BodyAsync(response)).GetProperty("items").EnumerateArray().ToList();
        items.ShouldHaveSingleItem().GetProperty("variantName").GetString().ShouldBe("Fast Charger");
    }

    [Fact]
    public async Task Low_stock_is_at_or_under_the_reorder_level()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var low = await VariantAsync(owner, "Low", reorderLevel: 5);
        var edge = await VariantAsync(owner, "Edge", reorderLevel: 5);
        var fine = await VariantAsync(owner, "Fine", reorderLevel: 5);
        var none = await VariantAsync(owner, "No level", reorderLevel: 0);
        await StockAsync(main, low, 2, 1m);
        await StockAsync(main, edge, 5, 1m);
        await StockAsync(main, fine, 6, 1m);
        await StockAsync(main, none, 3, 1m);

        using var endpoint = await owner.GetAsync($"{Stock}/low", Token);
        using var filter = await owner.GetAsync($"{Stock}?lowOnly=true", Token);

        foreach (var response in new[] { endpoint, filter })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var items = (await BodyAsync(response)).GetProperty("items").EnumerateArray().ToList();
            items.Select(item => item.GetProperty("variantName").GetString())
                .ShouldBe(new[] { "Edge", "Low" });
            items.ShouldAllBe(item => item.GetProperty("isLow").GetBoolean());
        }
    }

    [Fact]
    public async Task Staff_of_one_branch_see_only_their_branch_and_no_costs()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);
        await StockAsync(other, variant, 3, 20m);
        using var staff = ClientOf(await AddBranchStaffAsync(other, "Stock.View"));

        using var own = await staff.GetAsync(Stock, Token);
        using var same = await staff.GetAsync($"{Stock}?branchId={Text(other)}", Token);
        using var elsewhere = await staff.GetAsync($"{Stock}?branchId={Text(main)}", Token);

        var item = (await BodyAsync(own)).GetProperty("items").EnumerateArray().Single();
        item.GetProperty("goodsQuantity").GetInt32().ShouldBe(3);
        item.GetProperty("averageCost").ValueKind.ShouldBe(JsonValueKind.Null);
        item.GetProperty("companyCost").ValueKind.ShouldBe(JsonValueKind.Null);
        same.StatusCode.ShouldBe(HttpStatusCode.OK);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_without_a_branch_see_no_stock()
    {
        using var owner = await OwnerClientAsync();
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        await SetPermissionAsync(staff.Id, "Stock.View", PermissionEffect.Allow);
        using var client = ClientOf(staff);

        using var response = await client.GetAsync(Stock, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_owner_picks_the_branch_and_gets_the_main_one_by_default()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);
        await StockAsync(other, variant, 3, 20m);

        using var byDefault = await owner.GetAsync(Stock, Token);
        using var picked = await owner.GetAsync($"{Stock}?branchId={Text(other)}", Token);
        using var missing = await owner.GetAsync($"{Stock}?branchId=9999", Token);

        (await QuantityAsync(byDefault)).ShouldBe(10);
        (await QuantityAsync(picked)).ShouldBe(3);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_ledger_lists_the_newest_first_and_can_be_filtered()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Charger");
        var other = await VariantAsync(owner, "Cable");
        await StockAsync(main, variant, 10, 12m);
        await StockAsync(main, other, 4, 3m);
        (await PostAsync(owner, "adjust", new { variantId = variant, location = "goods", direction = "decrease", quantity = 2, reason = "broken" }))
            .StatusCode.ShouldBe(HttpStatusCode.OK);

        using var all = await owner.GetAsync($"{Stock}/movements", Token);
        using var byVariant = await owner.GetAsync($"{Stock}/movements?variantId={Text(variant)}", Token);
        using var byType = await owner.GetAsync($"{Stock}/movements?type=adjustmentOut", Token);
        using var future = await owner.GetAsync($"{Stock}/movements?from=2999-01-01T00:00:00Z", Token);
        using var paged = await owner.GetAsync($"{Stock}/movements?page=2&pageSize=2", Token);

        var items = (await BodyAsync(all)).GetProperty("items").EnumerateArray().ToList();
        items.Count.ShouldBe(3);
        items[0].GetProperty("type").GetString().ShouldBe("AdjustmentOut");
        items[0].GetProperty("quantityChange").GetInt32().ShouldBe(-2);
        items[0].GetProperty("quantityAfter").GetInt32().ShouldBe(8);
        items[0].GetProperty("reason").GetString().ShouldBe("broken");
        items[0].GetProperty("unitCost").GetDecimal().ShouldBe(12m);
        items[0].GetProperty("variantName").GetString().ShouldBe("Charger");
        (await BodyAsync(byVariant)).GetProperty("totalCount").GetInt32().ShouldBe(2);
        (await BodyAsync(byType)).GetProperty("totalCount").GetInt32().ShouldBe(1);
        (await BodyAsync(future)).GetProperty("totalCount").GetInt32().ShouldBe(0);
        (await BodyAsync(paged)).GetProperty("items").GetArrayLength().ShouldBe(1);
    }

    [Fact]
    public async Task Costs_in_the_ledger_are_hidden_from_who_may_not_see_them()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);
        using var staff = ClientOf(await AddBranchStaffAsync(main, "Stock.View"));
        using var withCost = ClientOf(await AddBranchStaffAsync(main, "Stock.View", "Products.ViewCost"));

        using var hidden = await staff.GetAsync($"{Stock}/movements", Token);
        using var shown = await withCost.GetAsync($"{Stock}/movements", Token);

        var line = (await BodyAsync(hidden)).GetProperty("items").EnumerateArray().Single();
        line.GetProperty("unitCost").ValueKind.ShouldBe(JsonValueKind.Null);
        line.GetProperty("costUnknown").GetBoolean().ShouldBeFalse();
        (await BodyAsync(shown)).GetProperty("items").EnumerateArray().Single()
            .GetProperty("unitCost").GetDecimal().ShouldBe(12m);
    }

    [Fact]
    public async Task The_summary_adds_up_each_kind_of_movement()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);
        await PostAsync(owner, "adjust", new { variantId = variant, location = "goods", direction = "decrease", quantity = 2, reason = "broken" });
        await PostAsync(owner, "adjust", new { variantId = variant, location = "goods", direction = "decrease", quantity = 1, reason = "lost" });
        using var staff = ClientOf(await AddBranchStaffAsync(main, "Stock.View"));

        using var response = await owner.GetAsync($"{Stock}/movements/summary", Token);
        using var plain = await staff.GetAsync($"{Stock}/movements/summary", Token);

        var rows = (await BodyAsync(response)).EnumerateArray().ToList();
        rows.Select(row => row.GetProperty("type").GetString()).ShouldBe(new[] { "OpeningBalance", "AdjustmentOut" });
        rows[0].GetProperty("quantityIn").GetInt32().ShouldBe(10);
        rows[0].GetProperty("netValue").GetDecimal().ShouldBe(120m);
        rows[1].GetProperty("count").GetInt32().ShouldBe(2);
        rows[1].GetProperty("quantityOut").GetInt32().ShouldBe(3);
        rows[1].GetProperty("netValue").GetDecimal().ShouldBe(-36m);
        (await BodyAsync(plain)).EnumerateArray().First().GetProperty("netValue").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task An_adjustment_changes_the_quantity_and_is_written_to_the_ledger()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);

        using var up = await PostAsync(owner, "adjust", new { variantId = variant, location = "storage", direction = "increase", quantity = 5, reason = "  found  " });
        using var down = await PostAsync(owner, "adjust", new { variantId = variant, location = "goods", direction = "decrease", quantity = 4, reason = "broken" });

        up.StatusCode.ShouldBe(HttpStatusCode.OK);
        var line = (await BodyAsync(up)).EnumerateArray().Single();
        line.GetProperty("type").GetString().ShouldBe("AdjustmentIn");
        line.GetProperty("quantityAfter").GetInt32().ShouldBe(5);
        line.GetProperty("unitCost").GetDecimal().ShouldBe(12m);
        down.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(down)).EnumerateArray().Single().GetProperty("quantityAfter").GetInt32().ShouldBe(6);
        (await MovementsAsync(variant)).Last().Reason.ShouldBe("broken");
        (await MovementsAsync(variant))[1].Reason.ShouldBe("found");
    }

    [Fact]
    public async Task An_adjustment_needs_a_reason_a_real_quantity_and_enough_stock()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 3, 12m);

        using var noReason = await PostAsync(owner, "adjust", new { variantId = variant, location = "goods", direction = "increase", quantity = 1, reason = "   " });
        using var zero = await PostAsync(owner, "adjust", new { variantId = variant, location = "goods", direction = "increase", quantity = 0, reason = "x" });
        using var badDirection = await PostAsync(owner, "adjust", new { variantId = variant, location = "goods", direction = "sideways", quantity = 1, reason = "x" });
        using var tooMuch = await PostAsync(owner, "adjust", new { variantId = variant, location = "goods", direction = "decrease", quantity = 4, reason = "x" });
        using var unknown = await PostAsync(owner, "adjust", new { variantId = variant + 100, location = "goods", direction = "increase", quantity = 1, reason = "x" });

        noReason.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        zero.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        badDirection.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(tooMuch)).ShouldBe("insufficient_stock");
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await MovementsAsync(variant)).Count.ShouldBe(1);
    }

    [Fact]
    public async Task The_same_adjustment_sent_twice_is_done_once()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);
        var key = Guid.NewGuid().ToString();
        var body = new { variantId = variant, location = "goods", direction = "decrease", quantity = 2, reason = "broken" };

        using var first = await PostAsync(owner, "adjust", body, key);
        using var second = await PostAsync(owner, "adjust", body, key);
        using var noKey = await PostAsync(owner, "adjust", body, key: null);

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        noKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await MovementsAsync(variant)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task Staff_adjust_only_their_own_branch_and_only_with_the_permission()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);
        await StockAsync(other, variant, 10, 20m);
        using var allowed = ClientOf(await AddBranchStaffAsync(other, "Stock.Adjust"));
        using var denied = ClientOf(await AddBranchStaffAsync(other, "Stock.View"));
        var body = new { variantId = variant, location = "goods", direction = "decrease", quantity = 1, reason = "broken" };

        using var done = await PostAsync(allowed, "adjust", body);
        using var elsewhere = await PostAsync(allowed, "adjust", new { branchId = main, variantId = variant, location = "goods", direction = "decrease", quantity = 1, reason = "broken" });
        using var refused = await PostAsync(denied, "adjust", body);

        done.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(done)).EnumerateArray().Single().GetProperty("unitCost").ValueKind.ShouldBe(JsonValueKind.Null);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GoodsAsync(main, variant)).ShouldBe(10);
        (await GoodsAsync(other, variant)).ShouldBe(9);
    }

    [Fact]
    public async Task A_transfer_moves_between_goods_and_storage()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);

        using var moved = await PostAsync(owner, "transfer", new { variantId = variant, from = "goods", to = "storage", quantity = 4, reason = "shelf" });
        using var tooMuch = await PostAsync(owner, "transfer", new { variantId = variant, from = "storage", to = "goods", quantity = 5 });
        using var same = await PostAsync(owner, "transfer", new { variantId = variant, from = "goods", to = "goods", quantity = 1 });

        moved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var lines = (await BodyAsync(moved)).EnumerateArray().ToList();
        lines.Select(line => line.GetProperty("type").GetString()).ShouldBe(new[] { "TransferOut", "TransferIn" });
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        same.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await GoodsAsync(main, variant)).ShouldBe(6);
    }

    [Fact]
    public async Task A_transfer_needs_its_own_permission_and_a_key()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Charger");
        await StockAsync(main, variant, 10, 12m);
        using var adjuster = ClientOf(await AddBranchStaffAsync(main, "Stock.Adjust"));
        var body = new { variantId = variant, from = "goods", to = "storage", quantity = 1 };

        using var refused = await PostAsync(adjuster, "transfer", body);
        using var noKey = await PostAsync(owner, "transfer", body, key: null);

        refused.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        noKey.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Reading_the_stock_needs_the_permission()
    {
        using var owner = await OwnerClientAsync();
        using var nobody = ClientOf(await AddStaffAsync(UserType.DesktopStaff));
        using var cashier = ClientOf(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));

        foreach (var path in new[] { string.Empty, "/low", "/movements", "/movements/summary" })
        {
            using var one = await nobody.GetAsync(Stock + path, Token);
            using var two = await cashier.GetAsync(Stock + path, Token);

            one.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
            two.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        }
    }

    private static async Task<int> QuantityAsync(HttpResponseMessage response) =>
        (await BodyAsync(response)).GetProperty("items").EnumerateArray().Single()
            .GetProperty("goodsQuantity").GetInt32();

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string action,
        object body,
        string? key = "default")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"{Stock}/{action}", UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };

        if (key is not null)
        {
            request.Headers.TryAddWithoutValidation(
                "Idempotency-Key",
                key == "default" ? Guid.NewGuid().ToString() : key);
        }

        return await client.SendAsync(request, Token);
    }

    private static async Task<int> VariantAsync(HttpClient client, string name, int reorderLevel = 0)
    {
        using var response = await client.PostAsJsonAsync(
            Products,
            new
            {
                name,
                isSerialTracked = false,
                returnAllowed = true,
                attributeIds = Array.Empty<int>(),
                variant = new { valueIds = Array.Empty<int>(), salePrice = 100m, minSalePrice = 80m, reorderLevel },
            },
            Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("variants")[0].GetProperty("id").GetInt32();
    }

    private async Task<int> MainBranchAsync()
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Branches
            .Where(branch => branch.IsMain)
            .Select(branch => branch.Id)
            .SingleAsync(Token);
    }

    private async Task<int> AddBranchAsync(string name)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = name };
        context.Branches.Add(branch);
        await context.SaveChangesAsync(Token);

        return branch.Id;
    }

    // Works in one branch only, with exactly the permissions given.
    private async Task<User> AddBranchStaffAsync(int branchId, params string[] permissions)
    {
        var user = await AddStaffAsync(UserType.DesktopStaff);

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await context.Users.SingleAsync(item => item.Id == user.Id, Token)).BranchId = branchId;
            await context.SaveChangesAsync(Token);
        }

        user.BranchId = branchId;

        foreach (var permission in permissions)
        {
            await SetPermissionAsync(user.Id, permission, PermissionEffect.Allow);
        }

        return user;
    }

    private async Task StockAsync(int branch, int variant, int goods, decimal cost, int storage = 0)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var service = scope.ServiceProvider.GetRequiredService<IStockService>();

        (await service.MoveAsync(
            new StockMoveRequest(
                branch,
                StockMovementType.OpeningBalance,
                StockLocation.Goods,
                [new StockLine(variant, goods, cost)]),
            Token)).IsSuccess.ShouldBeTrue();

        if (storage > 0)
        {
            (await service.MoveAsync(
                new StockMoveRequest(
                    branch,
                    StockMovementType.PurchaseIn,
                    StockLocation.Storage,
                    [new StockLine(variant, storage, cost)]),
                Token)).IsSuccess.ShouldBeTrue();
        }

        await transaction.CommitAsync(Token);
    }

    private async Task ReserveAsync(int branch, int variant, int quantity)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);

        (await scope.ServiceProvider.GetRequiredService<IStockService>().ReserveAsync(
            new StockReserveRequest(branch, [new StockLine(variant, quantity)]),
            Token)).IsSuccess.ShouldBeTrue();
        await transaction.CommitAsync(Token);
    }

    private async Task<int> GoodsAsync(int branch, int variant)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().StockLevels
            .IgnoreQueryFilters()
            .Where(level => level.BranchId == branch && level.VariantId == variant)
            .Select(level => level.Quantity)
            .SingleOrDefaultAsync(Token);
    }

    private async Task<List<StockMovement>> MovementsAsync(int variant)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().StockMovements
            .IgnoreQueryFilters()
            .Where(movement => movement.VariantId == variant)
            .OrderBy(movement => movement.Id)
            .ToListAsync(Token);
    }
}
