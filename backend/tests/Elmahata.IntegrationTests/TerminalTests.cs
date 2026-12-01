using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Registering, changing and reading cashier machines.</summary>
[Collection(DatabaseTestGroup.Name)]
public class TerminalTests : ShiftTestBase
{
    public TerminalTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Owner_registers_a_terminal_in_the_main_branch()
    {
        using var client = await OwnerClientAsync();

        using var response = await client.PostAsJsonAsync(
            Terminals,
            new { name = " Counter ", machineKey = " machine-1 " },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var terminal = await BodyAsync(response);
        terminal.GetProperty("name").GetString().ShouldBe("Counter");
        terminal.GetProperty("machineKey").GetString().ShouldBe("machine-1");
        terminal.GetProperty("branchId").GetInt32().ShouldBe(await MainBranchIdAsync());
        terminal.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        var record = (await RecordsAsync(ActivityActions.TerminalCreated)).ShouldHaveSingleItem();
        record.EntityType.ShouldBe(ActivityEntityTypes.Terminal);
        record.EntityId.ShouldBe(Text(terminal.GetProperty("id").GetInt32()));
        record.BranchId.ShouldBe(await MainBranchIdAsync());
    }

    [Fact]
    public async Task Machine_key_is_unique_across_branches()
    {
        using var client = await OwnerClientAsync();
        var key = await AddTerminalAsync();
        var branchId = await AddBranchAsync("Damietta");

        using var response = await client.PostAsJsonAsync(
            Terminals,
            new { name = "Counter", machineKey = key, branchId },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.MachineKeyTaken);
    }

    [Fact]
    public async Task Terminal_needs_an_active_branch()
    {
        using var client = await OwnerClientAsync();
        var closed = await AddBranchAsync("Closed", isActive: false);

        using var inactive = await client.PostAsJsonAsync(
            Terminals,
            new { name = "Counter", machineKey = "a", branchId = closed },
            Token);
        using var unknown = await client.PostAsJsonAsync(
            Terminals,
            new { name = "Counter", machineKey = "b", branchId = 999_999 },
            Token);

        inactive.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        unknown.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(unknown)).GetProperty("errors")
            .TryGetProperty("branchId", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Edit_changes_the_terminal_and_records_both_states()
    {
        using var client = await OwnerClientAsync();
        var key = await AddTerminalAsync();
        var id = await TerminalIdAsync(key);

        using var response = await PutAsync(client, id, "Back counter", "new-key", isActive: true);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetProperty("machineKey").GetString().ShouldBe("new-key");
        var record = (await RecordsAsync(ActivityActions.TerminalUpdated)).ShouldHaveSingleItem();
        record.OldValues.ShouldNotBeNull().ShouldContain(key);
        record.NewValues.ShouldNotBeNull().ShouldContain("new-key");
    }

    [Fact]
    public async Task Edit_cannot_take_the_key_of_another_terminal()
    {
        using var client = await OwnerClientAsync();
        var taken = await AddTerminalAsync();
        var id = await TerminalIdAsync(await AddTerminalAsync());

        using var response = await PutAsync(client, id, "Counter", taken, isActive: true);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.MachineKeyTaken);
    }

    [Fact]
    public async Task Terminal_with_an_open_shift_cannot_be_deactivated()
    {
        var (_, cashier) = await CashierAsync();
        var key = await AddTerminalAsync();
        var id = await TerminalIdAsync(key);
        var shiftId = await OpenedAsync(cashier, key, 100m);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var refused = await PutAsync(owner, id, "Counter", key, isActive: false);
        using var closed = await CloseAsync(cashier, shiftId, 100m);
        using var accepted = await PutAsync(owner, id, "Counter", key, isActive: false);

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(refused)).ShouldBe(ErrorCodes.TerminalHasOpenShift);
        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Unknown_terminal_is_not_found()
    {
        using var client = await OwnerClientAsync();

        using var response = await PutAsync(client, 999_999, "Counter", "key", isActive: true);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cashier_cannot_register_a_terminal()
    {
        var (_, client) = await CashierAsync();

        using var response = await client.PostAsJsonAsync(
            Terminals,
            new { name = "Counter", machineKey = "key" },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Cashier_lists_the_terminals_of_their_branch_without_keys()
    {
        var (_, client) = await CashierAsync();
        var own = await TerminalIdAsync(await AddTerminalAsync());
        await AddTerminalAsync(await AddBranchAsync("Damietta"));

        using var response = await client.GetAsync(Terminals, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var terminal = (await BodyAsync(response)).EnumerateArray().ToList().ShouldHaveSingleItem();
        terminal.GetProperty("id").GetInt32().ShouldBe(own);
        terminal.GetProperty("machineKey").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Owner_lists_every_terminal_with_its_key()
    {
        using var client = await OwnerClientAsync();
        await AddTerminalAsync();
        await AddTerminalAsync(await AddBranchAsync("Damietta"));

        using var response = await client.GetAsync(Terminals, Token);

        var terminals = (await BodyAsync(response)).EnumerateArray().ToList();
        terminals.Count.ShouldBe(2);
        terminals.ShouldAllBe(item => item.GetProperty("machineKey").ValueKind == JsonValueKind.String);
    }

    [Fact]
    public async Task Machine_finds_its_own_terminal()
    {
        var (_, client) = await CashierAsync();
        var key = await AddTerminalAsync();
        var elsewhere = await AddTerminalAsync(await AddBranchAsync("Damietta"));

        using var found = await client.GetAsync($"{Terminals}/current?machineKey={key}", Token);
        using var hidden = await client.GetAsync(
            $"{Terminals}/current?machineKey={elsewhere}",
            Token);
        using var missing = await client.GetAsync($"{Terminals}/current", Token);

        found.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(found)).GetProperty("id").GetInt32()
            .ShouldBe(await TerminalIdAsync(key));
        hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    private static Task<HttpResponseMessage> PutAsync(
        HttpClient client,
        int id,
        string name,
        string machineKey,
        bool isActive) =>
        client.PutAsJsonAsync($"{Terminals}/{Text(id)}", new { name, machineKey, isActive }, Token);
}
