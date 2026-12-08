using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The serial unit endpoints: registering, reading, finding by number and moving.</summary>
[Collection(DatabaseTestGroup.Name)]
public class SerialUnitsEndpointsTests : CatalogTestBase
{
    private const string Products = "/api/v1/products";
    private const string Units = "/api/v1/serial-units";
    private const string First = "350000000000014";
    private const string Second = "350000000000022";
    private const string Third = "350000000000030";
    private const string Fourth = "350000000000048";

    public SerialUnitsEndpointsTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Registering_saves_the_pieces_and_raises_the_stock()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);

        using var response = await RegisterAsync(owner, variant, (First, null, 100m), (Second, Third, 300m));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var items = (await BodyAsync(response)).EnumerateArray().ToList();
        items.Count.ShouldBe(2);
        items.ShouldAllBe(item => !item.GetProperty("reused").GetBoolean());
        items[0].GetProperty("serial1").GetString().ShouldBe(First);
        items[1].GetProperty("serial2").GetString().ShouldBe(Third);
        items[0].GetProperty("location").GetString().ShouldBe("Goods");
        (await RowsAsync()).Count.ShouldBe(2);
        using var stock = await owner.GetAsync("/api/v1/stock", Token);
        var row = (await BodyAsync(stock)).GetProperty("items").EnumerateArray().Single();
        row.GetProperty("goodsQuantity").GetInt32().ShouldBe(2);
        row.GetProperty("averageCost").GetDecimal().ShouldBe(200m);
        (await RowsAsync()).ShouldAllBe(unit => unit.BranchId == main);
    }

    [Fact]
    public async Task The_same_key_registers_once()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        var body = RegisterBody(variant, (First, null, 100m));
        var key = Guid.NewGuid().ToString();

        using var one = await PostAsync(owner, Units, body, key);
        using var two = await PostAsync(owner, Units, body, key);

        one.StatusCode.ShouldBe(HttpStatusCode.OK);
        two.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(two)).EnumerateArray().Single().GetProperty("unitId").GetInt64()
            .ShouldBe((await BodyAsync(one)).EnumerateArray().Single().GetProperty("unitId").GetInt64());
        (await RowsAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Registering_needs_an_idempotency_key()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);

        using var response = await PostAsync(owner, Units, RegisterBody(variant, (First, null, 1m)), key: null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await RowsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_number_in_the_shop_gives_a_conflict_and_saves_nothing()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 100m)));

        using var again = await RegisterAsync(owner, variant, (Second, null, 100m), (First, null, 100m));

        again.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(again)).ShouldBe("duplicate_serial");
        (await RowsAsync()).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("350000000000015")]
    [InlineData("   ")]
    [InlineData("")]
    public async Task A_wrong_number_is_a_bad_request(string serial)
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);

        using var response = await RegisterAsync(owner, variant, (serial, null, 1m));

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await RowsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Arabic_digits_are_saved_and_found_in_latin()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);

        using var response = await RegisterAsync(owner, variant, ("٣٥٠٠٠٠٠٠٠٠٠٠٠١٤", "۳۵۰۰۰۰۰۰۰۰۰۰۰۲۲", 100m));
        using var byFirst = await owner.GetAsync($"{Units}/lookup?serial={First}", Token);
        using var bySecond = await owner.GetAsync($"{Units}/lookup?serial={Uri.EscapeDataString(Arabic(Second))}", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(byFirst)).GetProperty("unit").GetProperty("serial1").GetString().ShouldBe(First);
        (await BodyAsync(bySecond)).GetProperty("unit").GetProperty("serial2").GetString().ShouldBe(Second);
    }

    [Fact]
    public async Task A_request_needs_pieces()
    {
        using var owner = await OwnerClientAsync();

        using var empty = await PostAsync(owner, Units, new { units = Array.Empty<object>() });
        using var missing = await PostAsync(owner, Units, new { });

        empty.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task A_variant_that_is_not_followed_by_serial_is_a_bad_request_and_a_missing_one_is_not_found()
    {
        using var owner = await OwnerClientAsync();
        var plain = await VariantAsync(owner, "Charger", serial: false);

        using var notTracked = await RegisterAsync(owner, plain, (First, null, 1m));
        using var missing = await RegisterAsync(owner, plain + 1000, (Second, null, 1m));

        notTracked.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await RowsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_opening_balance_and_storage_are_accepted_and_other_types_are_not()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);

        using var opening = await PostAsync(owner, Units, new
        {
            type = "openingBalance",
            location = "storage",
            units = new[] { new { variantId = variant, serial1 = First, condition = "used", unitCost = 50m } },
        });
        using var sale = await PostAsync(owner, Units, new
        {
            type = "saleOut",
            units = new[] { new { variantId = variant, serial1 = Second, condition = "new", unitCost = 50m } },
        });

        opening.StatusCode.ShouldBe(HttpStatusCode.OK);
        sale.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var unit = (await RowsAsync()).ShouldHaveSingleItem();
        unit.Location.ShouldBe(StockLocation.Storage);
        unit.Condition.ShouldBe(ProductUnitCondition.Used);
        using var movements = await owner.GetAsync("/api/v1/stock/movements?type=openingBalance", Token);
        (await BodyAsync(movements)).GetProperty("totalCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Registering_needs_its_permission_and_a_sign_in()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        using var viewer = ClientOf(await AddBranchStaffAsync(main, "SerialUnits.View", "Stock.Transfer"));
        using var anonymous = Factory.CreateClient();

        using var forbidden = await RegisterAsync(viewer, variant, (First, null, 1m));
        using var unauthorized = await RegisterAsync(anonymous, variant, (First, null, 1m));

        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        unauthorized.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await RowsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Staff_of_a_branch_register_into_their_own_branch_only()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Phone", serial: true);
        using var staff = ClientOf(await AddBranchStaffAsync(other, "SerialUnits.Manage"));

        using var own = await RegisterAsync(staff, variant, (First, null, 1m));
        using var elsewhere = await PostAsync(staff, Units, new
        {
            branchId = main,
            units = new[] { new { variantId = variant, serial1 = Second, condition = "new", unitCost = 1m } },
        });

        own.StatusCode.ShouldBe(HttpStatusCode.OK);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await RowsAsync()).ShouldHaveSingleItem().BranchId.ShouldBe(other);
    }

    [Fact]
    public async Task The_owner_can_register_into_a_named_branch()
    {
        using var owner = await OwnerClientAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Phone", serial: true);

        using var response = await PostAsync(owner, Units, new
        {
            branchId = other,
            units = new[] { new { variantId = variant, serial1 = First, condition = "new", unitCost = 1m } },
        });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RowsAsync()).ShouldHaveSingleItem().BranchId.ShouldBe(other);
    }

    [Fact]
    public async Task The_list_is_paged_and_filtered()
    {
        using var owner = await OwnerClientAsync();
        var phone = await VariantAsync(owner, "Phone", serial: true);
        var tablet = await VariantAsync(owner, "Tablet", serial: true);
        await OkAsync(RegisterAsync(owner, phone, (First, Fourth, 100m), (Second, null, 100m)));
        await OkAsync(RegisterAsync(owner, tablet, (Third, null, 100m)));
        await SetStatusAsync(Second, ProductUnitStatus.Sold);
        using var moveResponse = await PostAsync(owner, $"{Units}/{await IdOfAsync(Third)}/move", new { to = "storage" });
        moveResponse.StatusCode.ShouldBe(HttpStatusCode.OK);

        var all = await ListAsync(owner, string.Empty);
        var byVariant = await ListAsync(owner, $"?variantId={tablet}");
        var inStock = await ListAsync(owner, "?status=InStock");
        var sold = await ListAsync(owner, "?status=sold");
        var storage = await ListAsync(owner, "?location=storage");
        var byFirst = await ListAsync(owner, "?q=000000000014");
        var bySecondNumber = await ListAsync(owner, "?q=000000000048");
        var paged = await ListAsync(owner, "?page=2&pageSize=2");

        all.GetProperty("totalCount").GetInt32().ShouldBe(3);
        byVariant.GetProperty("items").EnumerateArray().Single().GetProperty("serial1").GetString().ShouldBe(Third);
        inStock.GetProperty("totalCount").GetInt32().ShouldBe(2);
        sold.GetProperty("items").EnumerateArray().Single().GetProperty("serial1").GetString().ShouldBe(Second);
        storage.GetProperty("items").EnumerateArray().Single().GetProperty("serial1").GetString().ShouldBe(Third);
        byFirst.GetProperty("items").EnumerateArray().Single().GetProperty("serial1").GetString().ShouldBe(First);
        bySecondNumber.GetProperty("items").EnumerateArray().Single().GetProperty("serial1").GetString().ShouldBe(First);
        paged.GetProperty("items").GetArrayLength().ShouldBe(1);
        paged.GetProperty("totalCount").GetInt32().ShouldBe(3);
        all.GetProperty("items")[0].GetProperty("variantName").GetString().ShouldBe("Tablet");
    }

    [Fact]
    public async Task The_list_rejects_a_bad_page_or_status()
    {
        using var owner = await OwnerClientAsync();

        using var page = await owner.GetAsync($"{Units}?page=0", Token);
        using var size = await owner.GetAsync($"{Units}?pageSize=101", Token);
        using var status = await owner.GetAsync($"{Units}?status=Gone", Token);

        page.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        size.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        status.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Staff_of_one_branch_list_their_own_branch_and_the_owner_picks_a_branch()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 1m)));
        await OkAsync(PostAsync(owner, Units, new
        {
            branchId = other,
            units = new[] { new { variantId = variant, serial1 = Second, condition = "new", unitCost = 1m } },
        }));
        using var staff = ClientOf(await AddBranchStaffAsync(other, "SerialUnits.View"));

        var own = await ListAsync(staff, string.Empty);
        using var elsewhere = await staff.GetAsync($"{Units}?branchId={Text(main)}", Token);
        var chosen = await ListAsync(owner, $"?branchId={Text(other)}");
        var mainList = await ListAsync(owner, string.Empty);

        own.GetProperty("items").EnumerateArray().Single().GetProperty("serial1").GetString().ShouldBe(Second);
        elsewhere.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        chosen.GetProperty("items").EnumerateArray().Single().GetProperty("serial1").GetString().ShouldBe(Second);
        mainList.GetProperty("items").EnumerateArray().Single().GetProperty("serial1").GetString().ShouldBe(First);
    }

    [Fact]
    public async Task Reading_needs_its_permission()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        using var nobody = ClientOf(await AddBranchStaffAsync(main, "Stock.View"));
        using var anonymous = Factory.CreateClient();

        using var list = await nobody.GetAsync(Units, Token);
        using var lookup = await nobody.GetAsync($"{Units}/lookup?serial={First}", Token);
        using var detail = await nobody.GetAsync($"{Units}/1", Token);
        using var signedOut = await anonymous.GetAsync(Units, Token);

        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        lookup.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        detail.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        signedOut.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_cost_is_shown_only_to_who_may_see_costs()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 750m)));
        var id = await IdOfAsync(First);
        using var plain = ClientOf(await AddBranchStaffAsync(main, "SerialUnits.View"));
        using var withCost = ClientOf(await AddBranchStaffAsync(main, "SerialUnits.View", "Products.ViewCost"));

        var hidden = await ListAsync(plain, string.Empty);
        var shown = await ListAsync(withCost, string.Empty);
        using var hiddenDetail = await plain.GetAsync($"{Units}/{id}", Token);
        using var shownDetail = await withCost.GetAsync($"{Units}/{id}", Token);
        using var hiddenLookup = await plain.GetAsync($"{Units}/lookup?serial={First}", Token);

        hidden.GetProperty("items")[0].GetProperty("unitCost").ValueKind.ShouldBe(JsonValueKind.Null);
        shown.GetProperty("items")[0].GetProperty("unitCost").GetDecimal().ShouldBe(750m);
        (await BodyAsync(hiddenDetail)).GetProperty("unitCost").ValueKind.ShouldBe(JsonValueKind.Null);
        (await BodyAsync(shownDetail)).GetProperty("unitCost").GetDecimal().ShouldBe(750m);
        (await BodyAsync(hiddenLookup)).GetProperty("unit").GetProperty("unitCost").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task One_piece_is_shown_with_its_details()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(PostAsync(owner, Units, new
        {
            units = new[]
            {
                new
                {
                    variantId = variant,
                    serial1 = First,
                    serial2 = Second,
                    condition = "used",
                    unitCost = 120m,
                    conditionNotes = "  cracked back  ",
                },
            },
        }));
        var id = await IdOfAsync(First);

        using var response = await owner.GetAsync($"{Units}/{id}", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(response);
        body.GetProperty("id").GetInt64().ShouldBe(id);
        body.GetProperty("variantName").GetString().ShouldBe("Phone");
        body.GetProperty("status").GetString().ShouldBe("InStock");
        body.GetProperty("condition").GetString().ShouldBe("Used");
        body.GetProperty("conditionNotes").GetString().ShouldBe("cracked back");
        body.GetProperty("serial2").GetString().ShouldBe(Second);
    }

    [Fact]
    public async Task A_missing_piece_or_a_piece_of_another_branch_is_not_found()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 1m)));
        var id = await IdOfAsync(First);
        using var staff = ClientOf(await AddBranchStaffAsync(other, "SerialUnits.View"));
        using var mainStaff = ClientOf(await AddBranchStaffAsync(main, "SerialUnits.View"));

        using var missing = await owner.GetAsync($"{Units}/{id + 1000}", Token);
        using var hidden = await staff.GetAsync($"{Units}/{id}", Token);
        using var visible = await mainStaff.GetAsync($"{Units}/{id}", Token);

        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        visible.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Lookup_finds_a_piece_by_either_number_in_any_branch_for_the_owner()
    {
        using var owner = await OwnerClientAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(PostAsync(owner, Units, new
        {
            branchId = other,
            units = new[] { new { variantId = variant, serial1 = First, serial2 = Second, condition = "new", unitCost = 1m } },
        }));

        using var byFirst = await owner.GetAsync($"{Units}/lookup?serial={First}", Token);
        using var bySecond = await owner.GetAsync($"{Units}/lookup?serial={Second}", Token);
        using var spaced = await owner.GetAsync($"{Units}/lookup?serial={Uri.EscapeDataString(" 35-000000-000001-4 ")}", Token);

        foreach (var response in new[] { byFirst, bySecond, spaced })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            var body = await BodyAsync(response);
            body.GetProperty("inOtherBranch").GetBoolean().ShouldBeFalse();
            body.GetProperty("unit").GetProperty("branchId").GetInt32().ShouldBe(other);
        }
    }

    [Fact]
    public async Task Lookup_shows_a_piece_of_another_branch_only_as_being_there()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, Second, 900m)));
        using var otherStaff = ClientOf(await AddBranchStaffAsync(other, "SerialUnits.View", "Products.ViewCost"));
        using var mainStaff = ClientOf(await AddBranchStaffAsync(main, "SerialUnits.View"));

        using var away = await otherStaff.GetAsync($"{Units}/lookup?serial={Second}", Token);
        using var here = await mainStaff.GetAsync($"{Units}/lookup?serial={Second}", Token);

        away.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(away);
        body.GetProperty("inOtherBranch").GetBoolean().ShouldBeTrue();
        body.GetProperty("unit").ValueKind.ShouldBe(JsonValueKind.Null);
        (await away.Content.ReadAsStringAsync(Token)).ShouldNotContain("900");
        (await BodyAsync(here)).GetProperty("unit").GetProperty("serial1").GetString().ShouldBe(First);
    }

    [Fact]
    public async Task Lookup_of_an_unknown_or_blank_number_fails()
    {
        using var owner = await OwnerClientAsync();

        using var unknown = await owner.GetAsync($"{Units}/lookup?serial={First}", Token);
        using var blank = await owner.GetAsync($"{Units}/lookup?serial=%20", Token);
        using var none = await owner.GetAsync($"{Units}/lookup", Token);

        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        blank.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        none.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Lookup_shows_a_sold_piece_with_its_status()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 1m)));
        await SetStatusAsync(First, ProductUnitStatus.Sold);

        using var response = await owner.GetAsync($"{Units}/lookup?serial={First}", Token);

        (await BodyAsync(response)).GetProperty("unit").GetProperty("status").GetString().ShouldBe("Sold");
    }

    [Fact]
    public async Task A_move_changes_the_place_of_the_piece_and_the_quantities_with_two_linked_lines()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 100m), (Second, null, 300m)));
        var id = await IdOfAsync(First);

        using var toStorage = await PostAsync(owner, $"{Units}/{id}/move", new { to = "storage", reason = "  back room  " });

        toStorage.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(toStorage);
        body.GetProperty("unitId").GetInt64().ShouldBe(id);
        body.GetProperty("location").GetString().ShouldBe("Storage");
        (await RowsAsync()).Single(unit => unit.Id == id).Location.ShouldBe(StockLocation.Storage);
        using var stock = await owner.GetAsync("/api/v1/stock", Token);
        var row = (await BodyAsync(stock)).GetProperty("items").EnumerateArray().Single();
        row.GetProperty("goodsQuantity").GetInt32().ShouldBe(1);
        row.GetProperty("storageQuantity").GetInt32().ShouldBe(1);
        row.GetProperty("averageCost").GetDecimal().ShouldBe(200m);
        var lines = (await MovementsAsync(variant)).Where(line => line.Type is StockMovementType.TransferIn or StockMovementType.TransferOut).ToList();
        lines.Count.ShouldBe(2);
        lines.Select(line => line.ProductUnitId).ShouldAllBe(unit => unit == id);
        lines.Select(line => line.TransferGroupId).Distinct().Count().ShouldBe(1);
        lines.ShouldAllBe(line => line.Reason == "back room" && line.BranchId == main);
        body.GetProperty("movementId").GetInt64().ShouldBe(lines.Max(line => line.Id));

        using var back = await PostAsync(owner, $"{Units}/{id}/move", new { to = "goods" });

        back.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RowsAsync()).Single(unit => unit.Id == id).Location.ShouldBe(StockLocation.Goods);
    }

    [Fact]
    public async Task A_move_with_the_same_key_happens_once()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 100m)));
        var id = await IdOfAsync(First);
        var key = Guid.NewGuid().ToString();

        using var one = await PostAsync(owner, $"{Units}/{id}/move", new { to = "storage" }, key);
        using var two = await PostAsync(owner, $"{Units}/{id}/move", new { to = "storage" }, key);

        one.StatusCode.ShouldBe(HttpStatusCode.OK);
        two.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await MovementsAsync(variant)).Count(line => line.Type == StockMovementType.TransferOut).ShouldBe(1);
    }

    [Fact]
    public async Task A_move_to_where_the_piece_already_is_is_refused()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 100m)));
        var id = await IdOfAsync(First);

        using var response = await PostAsync(owner, $"{Units}/{id}/move", new { to = "goods" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await MovementsAsync(variant)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task A_move_needs_a_real_place()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 100m)));
        var id = await IdOfAsync(First);

        using var wrong = await PostAsync(owner, $"{Units}/{id}/move", new { to = "shelf" });
        using var none = await PostAsync(owner, $"{Units}/{id}/move", new { });

        wrong.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        none.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(ProductUnitStatus.Sold)]
    [InlineData(ProductUnitStatus.Defective)]
    [InlineData(ProductUnitStatus.WrittenOff)]
    [InlineData(ProductUnitStatus.ReturnedToSupplier)]
    public async Task Only_a_piece_in_stock_can_be_moved(ProductUnitStatus status)
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 100m)));
        await SetStatusAsync(First, status);
        var id = await IdOfAsync(First);

        using var response = await PostAsync(owner, $"{Units}/{id}/move", new { to = "storage" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("unit_not_in_stock");
        (await RowsAsync()).Single().Location.ShouldBe(StockLocation.Goods);
        (await MovementsAsync(variant)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Moving_a_missing_piece_is_not_found()
    {
        using var owner = await OwnerClientAsync();

        using var response = await PostAsync(owner, $"{Units}/999999/move", new { to = "storage" });

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Moving_needs_its_permission_and_the_branch_of_the_piece()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var other = await AddBranchAsync("Other branch");
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 100m)));
        var id = await IdOfAsync(First);
        using var noPermission = ClientOf(await AddBranchStaffAsync(main, "SerialUnits.View"));
        using var elsewhere = ClientOf(await AddBranchStaffAsync(other, "Stock.Transfer"));
        using var allowed = ClientOf(await AddBranchStaffAsync(main, "Stock.Transfer"));

        using var forbidden = await PostAsync(noPermission, $"{Units}/{id}/move", new { to = "storage" });
        using var otherBranch = await PostAsync(elsewhere, $"{Units}/{id}/move", new { to = "storage" });
        using var fine = await PostAsync(allowed, $"{Units}/{id}/move", new { to = "storage" });

        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        otherBranch.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        fine.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_piece_in_a_counted_place_does_not_move()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 100m)));
        var id = await IdOfAsync(First);
        await OpenCountAsync(main, variant, StockLocation.Goods);

        using var response = await PostAsync(owner, $"{Units}/{id}/move", new { to = "storage" });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("stock_frozen_by_count");
        (await RowsAsync()).Single().Location.ShouldBe(StockLocation.Goods);
        (await MovementsAsync(variant)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task The_quantity_of_each_place_follows_the_pieces_after_many_moves()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 1m), (Second, null, 1m), (Third, null, 1m)));
        var first = await IdOfAsync(First);
        var second = await IdOfAsync(Second);

        (await PostAsync(owner, $"{Units}/{first}/move", new { to = "storage" })).Dispose();
        (await PostAsync(owner, $"{Units}/{second}/move", new { to = "storage" })).Dispose();
        (await PostAsync(owner, $"{Units}/{first}/move", new { to = "goods" })).Dispose();

        var units = await RowsAsync();
        using var stock = await owner.GetAsync("/api/v1/stock", Token);
        var row = (await BodyAsync(stock)).GetProperty("items").EnumerateArray().Single();
        row.GetProperty("goodsQuantity").GetInt32().ShouldBe(units.Count(unit => unit.Location == StockLocation.Goods));
        row.GetProperty("storageQuantity").GetInt32().ShouldBe(units.Count(unit => unit.Location == StockLocation.Storage));
        row.GetProperty("goodsQuantity").GetInt32().ShouldBe(2);
        row.GetProperty("storageQuantity").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task A_move_is_written_to_the_activity_log()
    {
        using var owner = await OwnerClientAsync();
        var variant = await VariantAsync(owner, "Phone", serial: true);
        await OkAsync(RegisterAsync(owner, variant, (First, null, 1m)));
        var id = await IdOfAsync(First);

        (await PostAsync(owner, $"{Units}/{id}/move", new { to = "storage", reason = "tidy" })).Dispose();

        var records = await RecordsAsync("Stock.Transferred");
        records.ShouldHaveSingleItem().Reason.ShouldBe("tidy");
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string url,
        object body,
        string? key = "default")
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url, UriKind.Relative))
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

    // The same number written with Arabic-Indic digits.
    private static string Arabic(string digits) =>
        string.Concat(digits.Select(digit => (char)('\u0660' + (digit - '0'))));

    private static async Task OkAsync(Task<HttpResponseMessage> request)
    {
        using var response = await request;
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static object RegisterBody(int variant, params (string Serial1, string? Serial2, decimal Cost)[] units) =>
        new
        {
            units = units.Select(unit => new
            {
                variantId = variant,
                serial1 = unit.Serial1,
                serial2 = unit.Serial2,
                condition = "new",
                unitCost = unit.Cost,
            }).ToArray(),
        };

    private static Task<HttpResponseMessage> RegisterAsync(
        HttpClient client,
        int variant,
        params (string Serial1, string? Serial2, decimal Cost)[] units) =>
        PostAsync(client, Units, RegisterBody(variant, units));

    private static async Task<JsonElement> ListAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync($"{Units}{query}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await BodyAsync(response);
    }

    private static async Task<int> VariantAsync(HttpClient client, string name, bool serial)
    {
        using var response = await client.PostAsJsonAsync(
            Products,
            new
            {
                name,
                isSerialTracked = serial,
                returnAllowed = true,
                attributeIds = Array.Empty<int>(),
                variant = new { valueIds = Array.Empty<int>(), salePrice = 100m, minSalePrice = 80m, reorderLevel = 0 },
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

    private async Task<List<ProductUnit>> RowsAsync()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.ProductUnits.IgnoreQueryFilters().AsNoTracking().OrderBy(unit => unit.Id).ToListAsync(Token);
    }

    private async Task<long> IdOfAsync(string serial1)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.ProductUnits
            .IgnoreQueryFilters()
            .Where(unit => unit.Serial1 == serial1)
            .Select(unit => unit.Id)
            .SingleAsync(Token);
    }

    private async Task SetStatusAsync(string serial1, ProductUnitStatus status)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var unit = await context.ProductUnits.IgnoreQueryFilters().SingleAsync(item => item.Serial1 == serial1, Token);
        unit.Status = status;
        await context.SaveChangesAsync(Token);
    }

    private async Task<List<StockMovement>> MovementsAsync(int variant)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.StockMovements
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(movement => movement.VariantId == variant)
            .OrderBy(movement => movement.Id)
            .ToListAsync(Token);
    }

    private async Task OpenCountAsync(int branch, int variant, StockLocation location)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var count = new StockCount
        {
            BranchId = branch,
            Location = location,
            Number = "SC-000001",
            Scope = StockCountScope.Selected,
            Status = StockCountStatus.Counting,
            StartedById = 1,
        };
        count.Lines.Add(new StockCountLine { VariantId = variant });
        context.StockCounts.Add(count);
        await context.SaveChangesAsync(Token);
    }
}
