using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Reading and changing the general and branch settings.</summary>
[Collection(DatabaseTestGroup.Name)]
public class SettingsTests : PrintProfileTestBase
{
    private const string SettingsUrl = "/api/v1/settings";

    public SettingsTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task The_general_settings_start_with_their_defaults()
    {
        using var owner = await OwnerClientAsync();

        using var response = await owner.GetAsync(SettingsUrl, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var settings = await BodyAsync(response);
        settings.GetProperty("branchId").ValueKind.ShouldBe(JsonValueKind.Null);
        settings.GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        settings.GetProperty("storePhone").ValueKind.ShouldBe(JsonValueKind.Null);
        settings.GetProperty("currency").GetString().ShouldBe("EGP");
        settings.GetProperty("taxEnabled").GetBoolean().ShouldBeFalse();
        settings.GetProperty("taxRate").GetDecimal().ShouldBe(0m);
        settings.GetProperty("businessDayStartHour").GetInt32().ShouldBe(0);
        settings.GetProperty("overridden").GetArrayLength().ShouldBe(0);
    }

    [Fact]
    public async Task The_general_settings_are_normalized_saved_and_recorded()
    {
        using var owner = await OwnerClientAsync();

        using var response = await PutSettingsAsync(
            owner,
            new
            {
                storeName = "  ELmahata Shop  ",
                storePhone = " +20 100-123 4567 ",
                currency = "usd",
                taxEnabled = "True",
                taxRate = "14.50",
                businessDayStartHour = "6",
            });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var settings = await BodyAsync(response);
        settings.GetProperty("storeName").GetString().ShouldBe("ELmahata Shop");
        settings.GetProperty("storePhone").GetString().ShouldBe("+20 100-123 4567");
        settings.GetProperty("currency").GetString().ShouldBe("USD");
        settings.GetProperty("taxEnabled").GetBoolean().ShouldBeTrue();
        settings.GetProperty("taxRate").GetDecimal().ShouldBe(14.5m);
        settings.GetProperty("businessDayStartHour").GetInt32().ShouldBe(6);
        using var read = await owner.GetAsync(SettingsUrl, Token);
        (await BodyAsync(read)).GetProperty("currency").GetString().ShouldBe("USD");
        var record = (await RecordsAsync(ActivityActions.SettingsUpdated)).ShouldHaveSingleItem();
        record.EntityType.ShouldBe(ActivityEntityTypes.Settings);
        record.EntityId.ShouldBe("general");
        record.OldValues.ShouldNotBeNull().ShouldContain("ELmahata Store");
        record.NewValues.ShouldNotBeNull().ShouldContain("ELmahata Shop");
    }

    [Fact]
    public async Task Only_the_settings_that_are_sent_change()
    {
        using var owner = await OwnerClientAsync();

        using var response = await PutSettingsAsync(owner, new { taxRate = "10" });

        var settings = await BodyAsync(response);
        settings.GetProperty("taxRate").GetDecimal().ShouldBe(10m);
        settings.GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        settings.GetProperty("currency").GetString().ShouldBe("EGP");
    }

    [Fact]
    public async Task Saving_the_same_values_again_records_nothing()
    {
        using var owner = await OwnerClientAsync();

        using var first = await PutSettingsAsync(owner, new { taxRate = "10" });
        using var again = await PutSettingsAsync(owner, new { taxRate = "10.00" });

        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.SettingsUpdated)).ShouldHaveSingleItem();
    }

    [Theory]
    [InlineData("storeName", "  Shop  ", "Shop")]
    [InlineData("storePhone", "  +20 100-123  ", "+20 100-123")]
    [InlineData("currency", "egp", "EGP")]
    [InlineData("taxEnabled", "TRUE", "True")]
    [InlineData("taxEnabled", "false", "False")]
    [InlineData("taxRate", "14", "14")]
    [InlineData("taxRate", "14.50", "14.5")]
    [InlineData("taxRate", "0.5", "0.5")]
    [InlineData("taxRate", "100", "100")]
    [InlineData("businessDayStartHour", "23", "23")]
    public async Task A_value_is_normalized_before_it_is_saved(string key, string written, string expected)
    {
        using var owner = await OwnerClientAsync();

        using var response = await PutSettingsAsync(owner, new Dictionary<string, object?> { [key] = written });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetProperty(key).ToString().ShouldBe(expected);
    }

    [Fact]
    public async Task Numbers_and_yes_or_no_can_be_written_as_json_values()
    {
        using var owner = await OwnerClientAsync();

        using var response = await PutSettingsAsync(
            owner,
            new { taxEnabled = true, taxRate = 14.5, businessDayStartHour = 6 });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var settings = await BodyAsync(response);
        settings.GetProperty("taxEnabled").GetBoolean().ShouldBeTrue();
        settings.GetProperty("taxRate").GetDecimal().ShouldBe(14.5m);
        settings.GetProperty("businessDayStartHour").GetInt32().ShouldBe(6);
    }

    [Theory]
    [InlineData("storeName", "   ")]
    [InlineData("storeName", "x101")]
    [InlineData("storePhone", "abc")]
    [InlineData("storePhone", "123456789012345678901")]
    [InlineData("currency", "EG")]
    [InlineData("currency", "EG1")]
    [InlineData("currency", "جنيه")]
    [InlineData("taxEnabled", "yes")]
    [InlineData("taxRate", "-1")]
    [InlineData("taxRate", "100.01")]
    [InlineData("taxRate", "1.234")]
    [InlineData("taxRate", "1,5")]
    [InlineData("taxRate", "abc")]
    [InlineData("businessDayStartHour", "24")]
    [InlineData("businessDayStartHour", "-1")]
    [InlineData("businessDayStartHour", "1.5")]
    public async Task A_value_that_does_not_fit_is_refused_and_nothing_is_saved(string key, string written)
    {
        using var owner = await OwnerClientAsync();
        var value = key == "storeName" && written == "x101" ? new string('x', 101) : written;

        using var response = await PutSettingsAsync(owner, new Dictionary<string, object?> { [key] = value });

        await ShouldRefuseFieldAsync(response, $"values.{key}");
        using var read = await owner.GetAsync(SettingsUrl, Token);
        (await BodyAsync(read)).GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        (await RecordsAsync(ActivityActions.SettingsUpdated)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Every_mistake_is_listed_and_the_good_values_are_not_saved_either()
    {
        using var owner = await OwnerClientAsync();

        using var response = await PutSettingsAsync(
            owner,
            new { storeName = "Good name", taxRate = "abc", currency = "x" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = (await BodyAsync(response)).GetProperty("errors");
        errors.TryGetProperty("values.taxRate", out _).ShouldBeTrue();
        errors.TryGetProperty("values.currency", out _).ShouldBeTrue();
        errors.TryGetProperty("values.storeName", out _).ShouldBeFalse();
        using var read = await owner.GetAsync(SettingsUrl, Token);
        (await BodyAsync(read)).GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
    }

    [Fact]
    public async Task Only_the_known_settings_can_be_written()
    {
        using var owner = await OwnerClientAsync();

        using var unknown = await PutSettingsAsync(owner, new { primaryColor = "red" });
        using var empty = await PutSettingsAsync(owner, new { });
        using var missing = await owner.PutAsJsonAsync(SettingsUrl, new { }, Token);
        using var twice = await owner.PutAsJsonAsync(
            SettingsUrl,
            new { values = new Dictionary<string, string> { ["taxRate"] = "1", ["TaxRate"] = "2" } },
            Token);
        using var list = await PutSettingsAsync(owner, new { taxRate = new[] { 1, 2 } });

        await ShouldRefuseFieldAsync(unknown, "values.primaryColor");
        await ShouldRefuseFieldAsync(empty, "values");
        await ShouldRefuseFieldAsync(missing, "values");
        await ShouldRefuseFieldAsync(twice, "values.TaxRate");
        await ShouldRefuseFieldAsync(list, "values.taxRate");
    }

    [Fact]
    public async Task A_general_setting_cannot_be_cleared_but_the_phone_can_be_emptied()
    {
        using var owner = await OwnerClientAsync();
        using var phone = await PutSettingsAsync(owner, new { storePhone = "0100" });

        using var cleared = await PutSettingsAsync(owner, new { taxRate = (string?)null });
        using var emptied = await PutSettingsAsync(owner, new { storePhone = " " });

        await ShouldRefuseFieldAsync(cleared, "values.taxRate");
        emptied.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(emptied)).GetProperty("storePhone").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task A_branch_has_its_own_values_and_inherits_the_rest()
    {
        using var owner = await OwnerClientAsync();
        var branch = await AddBranchAsync("Damietta");

        using var response = await PutSettingsAsync(owner, new { storeName = "Damietta Shop", taxRate = "5" }, branch);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var settings = await BodyAsync(response);
        settings.GetProperty("branchId").GetInt32().ShouldBe(branch);
        settings.GetProperty("storeName").GetString().ShouldBe("Damietta Shop");
        settings.GetProperty("currency").GetString().ShouldBe("EGP");
        OverriddenOf(settings).ShouldBe("storeName,taxRate");
        using var general = await owner.GetAsync(SettingsUrl, Token);
        (await BodyAsync(general)).GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        using var changed = await PutSettingsAsync(owner, new { currency = "usd" });
        using var read = await owner.GetAsync($"{SettingsUrl}?branchId={Text(branch)}", Token);
        var inherited = await BodyAsync(read);
        inherited.GetProperty("currency").GetString().ShouldBe("USD");
        inherited.GetProperty("storeName").GetString().ShouldBe("Damietta Shop");
        var record = (await RecordsAsync(ActivityActions.SettingsUpdated))
            .Single(item => item.EntityId == Text(branch));
        record.NewValues.ShouldNotBeNull().ShouldContain("Damietta Shop");
    }

    [Fact]
    public async Task Null_removes_the_value_of_a_branch_so_the_general_one_applies_again()
    {
        using var owner = await OwnerClientAsync();
        var branch = await AddBranchAsync("Damietta");
        using var set = await PutSettingsAsync(owner, new { storeName = "Damietta Shop" }, branch);

        using var removed = await PutSettingsAsync(owner, new { storeName = (string?)null }, branch);
        using var again = await PutSettingsAsync(owner, new { storeName = (string?)null }, branch);

        var settings = await BodyAsync(removed);
        settings.GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        settings.GetProperty("overridden").GetArrayLength().ShouldBe(0);
        again.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.SettingsUpdated)).Count.ShouldBe(2);
    }

    [Fact]
    public async Task A_branch_can_empty_a_phone_number_it_would_inherit()
    {
        using var owner = await OwnerClientAsync();
        var branch = await AddBranchAsync("Damietta");
        using var general = await PutSettingsAsync(owner, new { storePhone = "0100" });

        using var response = await PutSettingsAsync(owner, new { storePhone = "" }, branch);

        var settings = await BodyAsync(response);
        settings.GetProperty("storePhone").ValueKind.ShouldBe(JsonValueKind.Null);
        OverriddenOf(settings).ShouldBe("storePhone");
    }

    [Fact]
    public async Task An_unknown_branch_is_refused()
    {
        using var owner = await OwnerClientAsync();

        using var read = await owner.GetAsync($"{SettingsUrl}?branchId=999999", Token);
        using var changed = await PutSettingsAsync(owner, new { taxRate = "1" }, 999_999);

        await ShouldRefuseFieldAsync(read, "branchId");
        await ShouldRefuseFieldAsync(changed, "branchId");
    }

    [Fact]
    public async Task Settings_need_the_settings_permissions()
    {
        using var nobody = await StaffClientAsync(null);
        using var viewer = await StaffClientAsync(null, "Settings.View");

        using var hidden = await nobody.GetAsync(SettingsUrl, Token);
        using var read = await viewer.GetAsync(SettingsUrl, Token);
        using var changed = await PutSettingsAsync(viewer, new { taxRate = "1" });

        hidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        changed.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_work_with_the_settings_of_their_own_branch_only()
    {
        using var owner = await OwnerClientAsync();
        var main = await MainBranchIdAsync();
        var other = await AddBranchAsync("Damietta");
        using var staff = await StaffClientAsync(main, "Settings.View", "Settings.Update");

        using var read = await staff.GetAsync(SettingsUrl, Token);
        using var changed = await PutSettingsAsync(staff, new { storeName = "Main Shop" });
        using var elsewhereRead = await staff.GetAsync($"{SettingsUrl}?branchId={Text(other)}", Token);
        using var elsewhere = await PutSettingsAsync(staff, new { storeName = "Other" }, other);

        (await BodyAsync(read)).GetProperty("branchId").GetInt32().ShouldBe(main);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(changed)).GetProperty("branchId").GetInt32().ShouldBe(main);
        await ShouldRefuseFieldAsync(elsewhereRead, "branchId");
        await ShouldRefuseFieldAsync(elsewhere, "branchId");
        using var general = await owner.GetAsync(SettingsUrl, Token);
        (await BodyAsync(general)).GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        using var mainRead = await owner.GetAsync($"{SettingsUrl}?branchId={Text(main)}", Token);
        (await BodyAsync(mainRead)).GetProperty("storeName").GetString().ShouldBe("Main Shop");
    }

    private static string OverriddenOf(JsonElement settings) =>
        string.Join(",", settings.GetProperty("overridden").EnumerateArray().Select(item => item.GetString()));

    private static Task<HttpResponseMessage> PutSettingsAsync(
        HttpClient client,
        object values,
        int? branchId = null) =>
        client.PutAsJsonAsync(
            branchId is null ? SettingsUrl : $"{SettingsUrl}?branchId={Text(branchId.Value)}",
            new { values },
            Token);
}
