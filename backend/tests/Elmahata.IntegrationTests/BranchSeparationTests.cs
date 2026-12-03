using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>
/// Two branches side by side: a cashier of the second branch must not see or change anything
/// of the first, and the owner sees both.
/// </summary>
[Collection(DatabaseTestGroup.Name)]
public class BranchSeparationTests : PrintProfileTestBase
{
    private const string Terminals = "/api/v1/terminals";
    private const string Shifts = "/api/v1/shifts";
    private const string SettingsUrl = "/api/v1/settings";

    public BranchSeparationTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Cashier_lists_only_the_terminals_of_the_own_branch()
    {
        using var world = await WorldAsync();

        using var response = await world.Second.GetAsync(Terminals, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var ids = (await BodyAsync(response)).EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32()).ToList();
        ids.ShouldBe(new[] { world.SecondTerminalId });
    }

    [Fact]
    public async Task Cashier_cannot_open_a_shift_on_a_terminal_of_another_branch()
    {
        using var world = await WorldAsync();

        using var response = await OpenAsync(world.Second, world.FirstKey);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var all = await world.Owner.GetAsync(Shifts, Token);
        (await BodyAsync(all)).GetProperty("totalCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Cashier_cannot_see_or_close_a_shift_of_another_branch()
    {
        using var world = await WorldAsync();

        using var list = await world.Second.GetAsync(Shifts, Token);
        using var read = await world.Second.GetAsync($"{Shifts}/{Text(world.FirstShiftId)}", Token);
        using var close = await world.Second.PostAsJsonAsync(
            $"{Shifts}/{Text(world.FirstShiftId)}/close",
            new { actualCash = 100m },
            Token);

        (await BodyAsync(list)).GetProperty("totalCount").GetInt32().ShouldBe(0);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        close.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var still = await world.Owner.GetAsync($"{Shifts}/{Text(world.FirstShiftId)}", Token);
        (await BodyAsync(still)).GetProperty("closedAtUtc").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Cashier_cannot_read_or_change_a_template_of_another_branch()
    {
        using var world = await WorldAsync();
        var id = Text(world.FirstProfileId);

        using var list = await world.Second.GetAsync(Profiles, Token);
        using var read = await world.Second.GetAsync($"{Profiles}/{id}", Token);
        using var logo = await world.Second.GetAsync($"{Profiles}/{id}/logo", Token);
        using var update = await PutAsync(world.Second, world.FirstProfileId, ReceiptBody("Taken over"));
        using var setDefault = await world.Second.PostAsync(
            new Uri($"{Profiles}/{id}/set-default", UriKind.Relative),
            null,
            Token);
        using var delete = await world.Second.DeleteAsync($"{Profiles}/{id}", Token);

        (await BodyAsync(list)).EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32())
            .ShouldNotContain(world.FirstProfileId);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        logo.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        update.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        setDefault.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        delete.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var still = await world.Owner.GetAsync($"{Profiles}/{id}", Token);
        still.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(still)).GetProperty("name").GetString().ShouldBe("First branch receipt");
    }

    [Fact]
    public async Task Cashier_cannot_read_or_change_the_printers_of_a_terminal_of_another_branch()
    {
        using var world = await WorldAsync();
        var terminal = Text(world.FirstTerminalId);

        using var list = await world.Second.GetAsync($"{Terminals}/{terminal}/printers", Token);
        using var config = await world.Second.GetAsync($"{Terminals}/{terminal}/print-config", Token);
        using var set = await world.Second.PutAsJsonAsync(
            $"{Terminals}/{terminal}/printers/Receipt",
            new { printerName = "Stolen printer" },
            Token);
        using var remove = await world.Second.DeleteAsync($"{Terminals}/{terminal}/printers/Receipt", Token);

        list.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        config.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        set.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        remove.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var still = await world.Owner.GetAsync($"{Terminals}/{terminal}/printers", Token);
        (await BodyAsync(still)).EnumerateArray().ShouldBeEmpty();
    }

    [Fact]
    public async Task Cashier_cannot_read_or_change_the_settings_of_another_branch()
    {
        using var world = await WorldAsync();
        var url = $"{SettingsUrl}?branchId={Text(world.FirstBranchId)}";

        using var read = await world.Second.GetAsync(url, Token);
        using var write = await world.Second.PutAsJsonAsync(
            url,
            new { values = new { storeName = "Taken over" } },
            Token);

        await ShouldRefuseFieldAsync(read, "branchId");
        await ShouldRefuseFieldAsync(write, "branchId");
        using var owned = await world.Second.GetAsync(SettingsUrl, Token);
        owned.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var general = await world.Owner.GetAsync(url, Token);
        (await BodyAsync(general)).GetProperty("storeName").GetString().ShouldBe("First branch shop");
    }

    [Fact]
    public async Task Cashier_changes_the_settings_of_the_own_branch_only()
    {
        using var world = await WorldAsync();

        using var write = await world.Second.PutAsJsonAsync(
            SettingsUrl,
            new { values = new { storeName = "Second branch shop" } },
            Token);

        write.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var second = await world.Owner.GetAsync(
            $"{SettingsUrl}?branchId={Text(world.SecondBranchId)}",
            Token);
        using var first = await world.Owner.GetAsync(
            $"{SettingsUrl}?branchId={Text(world.FirstBranchId)}",
            Token);
        (await BodyAsync(second)).GetProperty("storeName").GetString().ShouldBe("Second branch shop");
        (await BodyAsync(first)).GetProperty("storeName").GetString().ShouldBe("First branch shop");
    }

    [Fact]
    public async Task Owner_sees_the_terminals_and_shifts_of_every_branch()
    {
        using var world = await WorldAsync();
        await OpenedAsync(world.Second, world.SecondKey);

        using var terminals = await world.Owner.GetAsync(Terminals, Token);
        using var shifts = await world.Owner.GetAsync(Shifts, Token);
        using var onlyFirst = await world.Owner.GetAsync(
            $"{Shifts}?branchId={Text(world.FirstBranchId)}",
            Token);
        using var onlySecond = await world.Owner.GetAsync(
            $"{Shifts}?branchId={Text(world.SecondBranchId)}",
            Token);

        (await BodyAsync(terminals)).EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32())
            .ShouldBe(new[] { world.FirstTerminalId, world.SecondTerminalId }, ignoreOrder: true);
        (await BodyAsync(shifts)).GetProperty("totalCount").GetInt32().ShouldBe(2);
        (await BodyAsync(onlyFirst)).GetProperty("totalCount").GetInt32().ShouldBe(1);
        (await BodyAsync(onlySecond)).GetProperty("totalCount").GetInt32().ShouldBe(1);
    }

    [Fact]
    public async Task Owner_reads_and_changes_the_templates_of_every_branch()
    {
        using var world = await WorldAsync();
        var secondProfile = await CreatedAsync(
            world.Owner,
            ReceiptBody("Second branch receipt"),
            "Receipt",
            world.SecondBranchId);

        using var first = await world.Owner.GetAsync(
            $"{Profiles}?kind=Receipt&branchId={Text(world.FirstBranchId)}",
            Token);
        using var second = await world.Owner.GetAsync(
            $"{Profiles}?kind=Receipt&branchId={Text(world.SecondBranchId)}",
            Token);
        using var update = await PutAsync(world.Owner, secondProfile, ReceiptBody("Renamed by owner"));

        (await BodyAsync(first)).EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32())
            .ShouldContain(world.FirstProfileId);
        (await BodyAsync(second)).EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt32())
            .ShouldContain(secondProfile);
        update.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(update)).GetProperty("name").GetString().ShouldBe("Renamed by owner");
    }

    [Fact]
    public async Task Owner_reads_the_settings_of_each_branch()
    {
        using var world = await WorldAsync();

        using var general = await world.Owner.GetAsync(SettingsUrl, Token);
        using var second = await world.Owner.GetAsync(
            $"{SettingsUrl}?branchId={Text(world.SecondBranchId)}",
            Token);
        using var first = await world.Owner.GetAsync(
            $"{SettingsUrl}?branchId={Text(world.FirstBranchId)}",
            Token);

        (await BodyAsync(general)).GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        (await BodyAsync(second)).GetProperty("storeName").GetString().ShouldBe("ELmahata Store");
        (await BodyAsync(first)).GetProperty("storeName").GetString().ShouldBe("First branch shop");
    }

    private static string Text(long value) => value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    private static Task<HttpResponseMessage> OpenAsync(HttpClient client, string machineKey) =>
        client.PostAsJsonAsync($"{Shifts}/open", new { machineKey, openingCash = 100m }, Token);

    private static async Task<long> OpenedAsync(HttpClient client, string machineKey)
    {
        using var response = await OpenAsync(client, machineKey);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt64();
    }

    private static async Task<(int Id, string Key)> AddTerminalAsync(
        HttpClient owner,
        string name,
        int branchId)
    {
        var key = Guid.NewGuid().ToString("N");
        using var response = await owner.PostAsJsonAsync(
            Terminals,
            new { name, machineKey = key, branchId },
            Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return ((await BodyAsync(response)).GetProperty("id").GetInt32(), key);
    }

    // The first branch is the main one. It has a terminal with an open shift, a receipt
    // template and its own shop name. The second branch has a terminal and a cashier.
    private async Task<World> WorldAsync()
    {
        var owner = await OwnerClientAsync();
        var firstBranch = await MainBranchIdAsync();
        var secondBranch = await AddBranchAsync("Damietta");

        var first = await AddTerminalAsync(owner, "First counter", firstBranch);
        var second = await AddTerminalAsync(owner, "Second counter", secondBranch);

        var firstCashier = await StaffClientAsync(firstBranch);
        var secondCashier = await StaffClientAsync(secondBranch, "Settings.View", "Settings.Update");
        var shiftId = await OpenedAsync(firstCashier, first.Key);

        var profileId = await CreatedAsync(
            owner,
            ReceiptBody("First branch receipt"),
            "Receipt",
            firstBranch);
        using var named = await owner.PutAsJsonAsync(
            $"{SettingsUrl}?branchId={Text(firstBranch)}",
            new { values = new { storeName = "First branch shop" } },
            Token);
        named.StatusCode.ShouldBe(HttpStatusCode.OK);

        return new World(
            owner,
            firstCashier,
            secondCashier,
            firstBranch,
            secondBranch,
            first.Id,
            first.Key,
            second.Id,
            second.Key,
            shiftId,
            profileId);
    }

    private sealed record World(
        HttpClient Owner,
        HttpClient First,
        HttpClient Second,
        int FirstBranchId,
        int SecondBranchId,
        int FirstTerminalId,
        string FirstKey,
        int SecondTerminalId,
        string SecondKey,
        long FirstShiftId,
        int FirstProfileId) : IDisposable
    {
        public void Dispose()
        {
            Owner.Dispose();
            First.Dispose();
            Second.Dispose();
        }
    }
}
