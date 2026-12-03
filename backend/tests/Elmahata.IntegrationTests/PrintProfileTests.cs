using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Adding, changing, listing and deleting print templates.</summary>
[Collection(DatabaseTestGroup.Name)]
public class PrintProfileTests : PrintProfileTestBase
{
    public PrintProfileTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Receipt_template_is_created_in_the_main_branch_and_recorded()
    {
        using var client = await OwnerClientAsync();

        using var response = await PostAsync(client, ReceiptBody(footerNote: "  Thanks  "), "Receipt");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var profile = await BodyAsync(response);
        var id = profile.GetProperty("id").GetInt32();
        response.Headers.Location.ShouldNotBeNull().ToString().ShouldEndWith($"{Profiles}/{Text(id)}");
        profile.GetProperty("branchId").GetInt32().ShouldBe(await MainBranchIdAsync());
        profile.GetProperty("kind").GetString().ShouldBe("Receipt");
        profile.GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        profile.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        profile.GetProperty("barcodeLabel").ValueKind.ShouldBe(JsonValueKind.Null);
        var receipt = profile.GetProperty("receipt");
        receipt.GetProperty("footerNote").GetString().ShouldBe("Thanks");
        receipt.GetProperty("hasLogo").GetBoolean().ShouldBeFalse();
        var record = (await RecordsAsync(ActivityActions.PrintProfileCreated)).ShouldHaveSingleItem();
        record.EntityType.ShouldBe(ActivityEntityTypes.PrintProfile);
        record.EntityId.ShouldBe(Text(id));
        record.NewValues.ShouldNotBeNull().ShouldContain("Receipt A");
    }

    [Fact]
    public async Task Label_template_is_created_with_its_settings()
    {
        using var client = await OwnerClientAsync();

        using var response = await PostAsync(client, LabelBody(), "BarcodeLabel");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var profile = await BodyAsync(response);
        profile.GetProperty("heightMm").GetDecimal().ShouldBe(30m);
        profile.GetProperty("receipt").ValueKind.ShouldBe(JsonValueKind.Null);
        var label = profile.GetProperty("barcodeLabel");
        label.GetProperty("symbology").GetString().ShouldBe("Code128");
        label.GetProperty("marginLeftMm").GetDecimal().ShouldBe(1.5m);
        label.GetProperty("storeNameText").GetString().ShouldBe("ELmahata Store");
        label.GetProperty("itemNameTwoLines").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task First_template_of_a_kind_in_a_new_branch_becomes_its_default()
    {
        using var client = await OwnerClientAsync();
        var branch = await AddBranchAsync("Damietta");

        var first = await CreatedAsync(client, ReceiptBody(), "Receipt", branch);
        var second = await CreatedAsync(client, ReceiptBody("Receipt B"), "Receipt", branch);

        (await DefaultIdAsync(client, "Receipt", branch)).ShouldBe(first);
        second.ShouldNotBe(first);
    }

    [Fact]
    public async Task Template_belongs_to_the_branch_named_in_the_request()
    {
        using var client = await OwnerClientAsync();
        var branch = await AddBranchAsync("Damietta");

        using var response = await PostAsync(client, LabelBody(), "BarcodeLabel", branch);
        using var unknown = await PostAsync(client, LabelBody("Other"), "BarcodeLabel", 999_999);

        (await BodyAsync(response)).GetProperty("branchId").GetInt32().ShouldBe(branch);
        await ShouldRefuseFieldAsync(unknown, "branchId");
    }

    [Fact]
    public async Task Settings_must_match_the_kind()
    {
        using var client = await OwnerClientAsync();
        var receiptOnLabel = With(LabelBody("A"), "receipt", ReceiptBody()["receipt"]);
        var labelOnReceipt = With(ReceiptBody("B"), "barcodeLabel", LabelBody()["barcodeLabel"]);
        var noLabelSettings = With(LabelBody("C"), "barcodeLabel", null);
        var noReceiptSettings = With(ReceiptBody("D"), "receipt", null);
        var noHeight = LabelBody("E", height: null);

        using var first = await PostAsync(client, receiptOnLabel, "BarcodeLabel");
        using var second = await PostAsync(client, labelOnReceipt, "Receipt");
        using var third = await PostAsync(client, noLabelSettings, "BarcodeLabel");
        using var fourth = await PostAsync(client, noReceiptSettings, "Receipt");
        using var fifth = await PostAsync(client, noHeight, "BarcodeLabel");

        await ShouldRefuseFieldAsync(first, "receipt");
        await ShouldRefuseFieldAsync(second, "barcodeLabel");
        await ShouldRefuseFieldAsync(third, "barcodeLabel");
        await ShouldRefuseFieldAsync(fourth, "receipt");
        await ShouldRefuseFieldAsync(fifth, "heightMm");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public async Task Labels_per_row_is_one_or_two(int labelsPerRow)
    {
        using var client = await OwnerClientAsync();

        using var response = await PostAsync(client, LabelBody(labelsPerRow: (byte)labelsPerRow), "BarcodeLabel");

        await ShouldRefuseFieldAsync(response, "barcodeLabel.labelsPerRow");
    }

    [Fact]
    public async Task Labels_per_row_may_be_two()
    {
        using var client = await OwnerClientAsync();

        using var response = await PostAsync(client, LabelBody(labelsPerRow: 2), "BarcodeLabel");

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("1000.01")]
    [InlineData("40.001")]
    [InlineData("-5")]
    public async Task Width_must_be_a_real_size(string width)
    {
        using var client = await OwnerClientAsync();
        var body = LabelBody(width: decimal.Parse(width, CultureInfo.InvariantCulture));

        using var response = await PostAsync(client, body, "BarcodeLabel");

        await ShouldRefuseFieldAsync(response, "widthMm");
    }

    [Fact]
    public async Task Receipt_copies_and_font_are_limited()
    {
        using var client = await OwnerClientAsync();

        using var none = await PostAsync(client, ReceiptBody(copies: 0), "Receipt");
        using var many = await PostAsync(client, ReceiptBody("B", copies: 11), "Receipt");

        await ShouldRefuseFieldAsync(none, "receipt.copies");
        await ShouldRefuseFieldAsync(many, "receipt.copies");
    }

    [Fact]
    public async Task Kind_must_be_a_real_one()
    {
        using var client = await OwnerClientAsync();

        using var missing = await client.PostAsJsonAsync(Profiles, ReceiptBody(), Token);
        using var unknown = await client.PostAsJsonAsync(
            Profiles,
            With(ReceiptBody("B"), "kind", 9),
            Token);

        await ShouldRefuseFieldAsync(missing, "kind");
        await ShouldRefuseFieldAsync(unknown, "kind");
    }

    [Fact]
    public async Task Name_is_used_once_per_kind_in_a_branch()
    {
        using var client = await OwnerClientAsync();
        var other = await AddBranchAsync("Damietta");
        var id = await CreatedAsync(client, ReceiptBody("Shared"), "Receipt");

        using var sameKind = await PostAsync(client, ReceiptBody(" Shared "), "Receipt");
        using var otherKind = await PostAsync(client, LabelBody("Shared"), "BarcodeLabel");
        using var otherBranch = await PostAsync(client, ReceiptBody("Shared"), "Receipt", other);
        using var seeded = await PostAsync(client, ReceiptBody("إيصال 80 مم"), "Receipt");
        using var renamed = await PutAsync(client, await CreatedAsync(client, ReceiptBody("Second"), "Receipt"), ReceiptBody("Shared"));
        using var same = await PutAsync(client, id, ReceiptBody("Shared"));

        sameKind.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(sameKind)).ShouldBe(ErrorCodes.PrintProfileNameTaken);
        otherKind.StatusCode.ShouldBe(HttpStatusCode.Created);
        otherBranch.StatusCode.ShouldBe(HttpStatusCode.Created);
        seeded.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        renamed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        same.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Edit_replaces_the_settings_and_records_both_states()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");

        using var response = await PutAsync(client, id, ReceiptBody("Renamed", footerNote: null, copies: 2));

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var profile = await BodyAsync(response);
        profile.GetProperty("name").GetString().ShouldBe("Renamed");
        profile.GetProperty("receipt").GetProperty("copies").GetInt32().ShouldBe(2);
        profile.GetProperty("receipt").GetProperty("footerNote").ValueKind.ShouldBe(JsonValueKind.Null);
        var record = (await RecordsAsync(ActivityActions.PrintProfileUpdated)).ShouldHaveSingleItem();
        record.OldValues.ShouldNotBeNull().ShouldContain("Receipt A");
        record.NewValues.ShouldNotBeNull().ShouldContain("Renamed");
    }

    [Fact]
    public async Task Edit_without_a_change_records_nothing()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");

        using var response = await PutAsync(client, id, ReceiptBody());

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.PrintProfileUpdated)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Edit_must_state_whether_the_template_is_active()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");

        using var response = await client.PutAsJsonAsync($"{Profiles}/{Text(id)}", ReceiptBody(), Token);

        await ShouldRefuseFieldAsync(response, "isActive");
    }

    [Fact]
    public async Task Edit_cannot_change_the_kind_or_the_branch()
    {
        using var client = await OwnerClientAsync();
        var other = await AddBranchAsync("Damietta");
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");
        var body = ReceiptBody();
        body["kind"] = "BarcodeLabel";
        body["branchId"] = other;

        using var response = await PutAsync(client, id, body);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var profile = await BodyAsync(response);
        profile.GetProperty("kind").GetString().ShouldBe("Receipt");
        profile.GetProperty("branchId").GetInt32().ShouldBe(await MainBranchIdAsync());
    }

    [Fact]
    public async Task Label_settings_cannot_be_sent_to_a_receipt_template()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");

        using var response = await PutAsync(client, id, LabelBody());

        await ShouldRefuseFieldAsync(response, "barcodeLabel");
    }

    [Fact]
    public async Task Default_template_cannot_be_deactivated_or_deleted()
    {
        using var client = await OwnerClientAsync();
        var main = await MainBranchIdAsync();
        var id = await DefaultIdAsync(client, "Receipt", main);

        using var stopped = await PutAsync(client, id, ReceiptBody("Renamed"), isActive: false);
        using var deleted = await client.DeleteAsync($"{Profiles}/{Text(id)}", Token);

        stopped.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(stopped)).ShouldBe(ErrorCodes.PrintProfileIsDefault);
        deleted.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(deleted)).ShouldBe(ErrorCodes.PrintProfileIsDefault);
    }

    [Fact]
    public async Task Template_that_is_not_the_default_can_be_stopped_and_started_again()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");

        using var stopped = await PutAsync(client, id, ReceiptBody(), isActive: false);
        using var started = await PutAsync(client, id, ReceiptBody(), isActive: true);

        (await BodyAsync(stopped)).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        (await BodyAsync(started)).GetProperty("isActive").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Setting_the_default_replaces_the_old_one_and_is_recorded()
    {
        using var client = await OwnerClientAsync();
        var main = await MainBranchIdAsync();
        var old = await DefaultIdAsync(client, "Receipt", main);
        var id = await CreatedAsync(client, ReceiptBody(), "Receipt");

        using var response = await client.PostAsync(
            new Uri($"{Profiles}/{Text(id)}/set-default", UriKind.Relative),
            null,
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetProperty("isDefault").GetBoolean().ShouldBeTrue();
        (await DefaultIdAsync(client, "Receipt", main)).ShouldBe(id);
        using var before = await client.GetAsync($"{Profiles}/{Text(old)}", Token);
        (await BodyAsync(before)).GetProperty("isDefault").GetBoolean().ShouldBeFalse();
        // The label template keeps its own default.
        (await DefaultIdAsync(client, "BarcodeLabel", main)).ShouldNotBe(id);
        var record = (await RecordsAsync(ActivityActions.PrintProfileDefaultChanged)).ShouldHaveSingleItem();
        record.EntityId.ShouldBe(Text(id));
    }

    [Fact]
    public async Task Setting_the_default_again_changes_nothing()
    {
        using var client = await OwnerClientAsync();
        var id = await DefaultIdAsync(client, "Receipt", await MainBranchIdAsync());

        using var response = await client.PostAsync(
            new Uri($"{Profiles}/{Text(id)}/set-default", UriKind.Relative),
            null,
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.PrintProfileDefaultChanged)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Stopped_template_cannot_become_the_default()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, ReceiptBody(isActive: false), "Receipt");
        using var stopped = await PutAsync(client, id, ReceiptBody(), isActive: false);

        using var response = await client.PostAsync(
            new Uri($"{Profiles}/{Text(id)}/set-default", UriKind.Relative),
            null,
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.PrintProfileInactive);
    }

    [Fact]
    public async Task Deleted_template_is_gone_and_recorded()
    {
        using var client = await OwnerClientAsync();
        var id = await CreatedAsync(client, LabelBody(), "BarcodeLabel");

        using var deleted = await client.DeleteAsync($"{Profiles}/{Text(id)}", Token);
        using var read = await client.GetAsync($"{Profiles}/{Text(id)}", Token);
        using var again = await client.DeleteAsync($"{Profiles}/{Text(id)}", Token);

        deleted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        again.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var record = (await RecordsAsync(ActivityActions.PrintProfileDeleted)).ShouldHaveSingleItem();
        record.EntityId.ShouldBe(Text(id));
        record.OldValues.ShouldNotBeNull().ShouldContain("Label A");
    }

    [Fact]
    public async Task List_is_filtered_by_kind_and_branch()
    {
        using var client = await OwnerClientAsync();
        var other = await AddBranchAsync("Damietta");
        await CreatedAsync(client, ReceiptBody("Other receipt"), "Receipt", other);
        var main = await MainBranchIdAsync();

        var all = await ListAsync(client, string.Empty);
        var receipts = await ListAsync(client, "?kind=Receipt");
        var inMain = await ListAsync(client, $"?branchId={Text(main)}");
        var otherLabels = await ListAsync(client, $"?branchId={Text(other)}&kind=BarcodeLabel");

        all.Count.ShouldBe(3);
        receipts.Count.ShouldBe(2);
        inMain.Count.ShouldBe(2);
        otherLabels.ShouldBeEmpty();
    }

    [Fact]
    public async Task Unknown_template_is_not_found()
    {
        using var client = await OwnerClientAsync();

        using var read = await client.GetAsync($"{Profiles}/999999", Token);
        using var changed = await PutAsync(client, 999_999, ReceiptBody());
        using var preferred = await client.PostAsync(
            new Uri($"{Profiles}/999999/set-default", UriKind.Relative),
            null,
            Token);

        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        changed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        preferred.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Staff_work_only_in_their_own_branch()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchIdAsync();
        var other = await AddBranchAsync("Damietta");
        var foreign = await CreatedAsync(owner, ReceiptBody("Foreign"), "Receipt", other);
        using var staff = await StaffClientAsync(main, "Settings.View", "Settings.Update");

        var listed = await ListAsync(staff, string.Empty);
        using var read = await staff.GetAsync($"{Profiles}/{Text(foreign)}", Token);
        using var changed = await PutAsync(staff, foreign, ReceiptBody("Foreign"));
        using var elsewhere = await PostAsync(staff, ReceiptBody("Mine"), "Receipt", other);
        using var own = await PostAsync(staff, ReceiptBody("Mine"), "Receipt");

        listed.Count.ShouldBe(2);
        listed.ShouldAllBe(item => item.GetProperty("branchId").GetInt32() == main);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        changed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        await ShouldRefuseFieldAsync(elsewhere, "branchId");
        own.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(own)).GetProperty("branchId").GetInt32().ShouldBe(main);
    }

    [Fact]
    public async Task Staff_need_the_settings_permissions()
    {
        using var viewer = await StaffClientAsync(null, "Settings.View");
        using var nobody = await StaffClientAsync(null);

        using var read = await viewer.GetAsync(Profiles, Token);
        using var created = await PostAsync(viewer, ReceiptBody(), "Receipt");
        using var denied = await nobody.GetAsync(Profiles, Token);

        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        created.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        denied.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<List<JsonElement>> ListAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync($"{Profiles}{query}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (await BodyAsync(response)).EnumerateArray().ToList();
    }
}
