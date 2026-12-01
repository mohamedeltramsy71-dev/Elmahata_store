using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Security;
using Elmahata.Application.Shifts;
using Elmahata.Domain.Identity;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Opening, closing and reading shifts.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ShiftTests : ShiftTestBase
{
    public ShiftTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Cashier_opens_a_shift_which_is_recorded()
    {
        var (user, client) = await CashierAsync();
        var key = await AddTerminalAsync();

        using var response = await OpenAsync(client, key, 150.50m);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var shift = await BodyAsync(response);
        var id = shift.GetProperty("id").GetInt64();
        response.Headers.Location.ShouldNotBeNull().ToString().ShouldEndWith($"{Shifts}/{Text(id)}");
        shift.GetProperty("status").GetString().ShouldBe("Open");
        shift.GetProperty("cashierId").GetInt32().ShouldBe(user.Id);
        shift.GetProperty("terminalId").GetInt32().ShouldBe(await TerminalIdAsync(key));
        shift.GetProperty("branchId").GetInt32().ShouldBe(await MainBranchIdAsync());
        shift.GetProperty("openingCash").GetDecimal().ShouldBe(150.50m);
        var record = (await RecordsAsync(ActivityActions.ShiftOpened)).ShouldHaveSingleItem();
        record.EntityType.ShouldBe(ActivityEntityTypes.Shift);
        record.EntityId.ShouldBe(Text(id));
        record.UserId.ShouldBe(user.Id);
        record.BranchId.ShouldBe(await MainBranchIdAsync());
    }

    [Fact]
    public async Task Open_shift_shows_no_expected_amount()
    {
        var (_, client) = await CashierAsync();
        var id = await OpenedAsync(client, await AddTerminalAsync());

        using var response = await client.GetAsync($"{Shifts}/current", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var shift = await BodyAsync(response);
        shift.GetProperty("id").GetInt64().ShouldBe(id);
        shift.GetProperty("expectedCash").ValueKind.ShouldBe(JsonValueKind.Null);
        shift.GetProperty("difference").ValueKind.ShouldBe(JsonValueKind.Null);
        shift.GetProperty("closeAttempts").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Current_shift_is_not_found_when_none_is_open()
    {
        var (_, client) = await CashierAsync();

        using var response = await client.GetAsync($"{Shifts}/current", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cashier_cannot_have_two_open_shifts()
    {
        var (_, client) = await CashierAsync();
        await OpenedAsync(client, await AddTerminalAsync());

        using var response = await OpenAsync(client, await AddTerminalAsync());

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.ShiftAlreadyOpen);
    }

    [Fact]
    public async Task Terminal_cannot_have_two_open_shifts()
    {
        var (_, first) = await CashierAsync();
        var (_, second) = await CashierAsync();
        var key = await AddTerminalAsync();
        await OpenedAsync(first, key);

        using var response = await OpenAsync(second, key);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.TerminalBusy);
    }

    [Fact]
    public async Task Terminal_of_another_branch_is_not_found()
    {
        var (_, client) = await CashierAsync();
        var key = await AddTerminalAsync(await AddBranchAsync("Damietta"));

        using var response = await OpenAsync(client, key);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Unknown_machine_is_not_found()
    {
        var (_, client) = await CashierAsync();

        using var response = await OpenAsync(client, "unknown");

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Owner_opens_a_shift_in_any_branch()
    {
        using var client = await OwnerClientAsync();
        var branchId = await AddBranchAsync("Damietta");

        using var response = await OpenAsync(client, await AddTerminalAsync(branchId));

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(response)).GetProperty("branchId").GetInt32().ShouldBe(branchId);
    }

    [Fact]
    public async Task Deactivated_terminal_takes_no_shift()
    {
        var (_, client) = await CashierAsync();
        var key = await AddTerminalAsync(isActive: false);

        using var response = await OpenAsync(client, key);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.TerminalInactive);
    }

    [Fact]
    public async Task Deactivated_branch_takes_no_shift()
    {
        using var client = await OwnerClientAsync();
        var key = await AddTerminalAsync(await AddBranchAsync("Closed", isActive: false));

        using var response = await OpenAsync(client, key);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.BranchInactive);
    }

    [Fact]
    public async Task Website_staff_cannot_open_a_shift()
    {
        await SeedAsync();
        var staff = await AddStaffAsync(UserType.WebStaff);
        // A permission of the cashier application means nothing to a website account.
        await SetPermissionAsync(staff.Id, "Shifts.Open", PermissionEffect.Allow);
        using var client = ClientOf(staff);

        using var response = await OpenAsync(client, await AddTerminalAsync());

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("10.001")]
    [InlineData("1000000000.01")]
    public async Task Opening_amount_must_be_counted_money(string amount)
    {
        var (_, client) = await CashierAsync();
        var value = decimal.Parse(amount, CultureInfo.InvariantCulture);

        using var response = await OpenAsync(client, await AddTerminalAsync(), value);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("errors")
            .TryGetProperty("openingCash", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Opening_amount_must_be_stated()
    {
        var (_, client) = await CashierAsync();
        var key = await AddTerminalAsync();

        using var response = await client.PostAsJsonAsync(
            $"{Shifts}/open",
            new { machineKey = key },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Drawer_may_start_empty()
    {
        var (_, client) = await CashierAsync();

        using var response = await OpenAsync(client, await AddTerminalAsync(), 0m);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Matching_count_closes_without_a_note()
    {
        var (user, client) = await CashierAsync();
        var id = await OpenedAsync(client, await AddTerminalAsync(), 100m);

        using var response = await CloseAsync(client, id, 100m);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var shift = await BodyAsync(response);
        shift.GetProperty("status").GetString().ShouldBe("Closed");
        shift.GetProperty("expectedCash").GetDecimal().ShouldBe(100m);
        shift.GetProperty("actualCash").GetDecimal().ShouldBe(100m);
        shift.GetProperty("difference").GetDecimal().ShouldBe(0m);
        shift.GetProperty("closedById").GetInt32().ShouldBe(user.Id);
        shift.GetProperty("closeAttempts").ValueKind.ShouldBe(JsonValueKind.Null);
        (await RecordsAsync(ActivityActions.ShiftClosed)).ShouldHaveSingleItem();
        (await RecordsAsync(ActivityActions.ShiftCloseRejected)).ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task Difference_without_a_note_is_refused_and_recorded(string? notes)
    {
        var (user, client) = await CashierAsync();
        var id = await OpenedAsync(client, await AddTerminalAsync(), 100m);

        using var response = await CloseAsync(client, id, 90m, notes);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var body = await BodyAsync(response);
        body.GetProperty("code").GetString().ShouldBe(ErrorCodes.CloseNoteRequired);
        // The cashier is not told the expected amount, nor the difference.
        body.TryGetProperty("expectedCash", out _).ShouldBeFalse();
        body.TryGetProperty("difference", out _).ShouldBeFalse();
        var record = (await RecordsAsync(ActivityActions.ShiftCloseRejected)).ShouldHaveSingleItem();
        record.UserId.ShouldBe(user.Id);
        record.EntityId.ShouldBe(Text(id));
        using var current = await client.GetAsync($"{Shifts}/current", Token);
        current.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Shortage_with_a_note_is_closed_and_kept()
    {
        var (_, client) = await CashierAsync();
        var id = await OpenedAsync(client, await AddTerminalAsync(), 100m);

        using var response = await CloseAsync(client, id, 89.75m, " Short ");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var shift = await BodyAsync(response);
        shift.GetProperty("difference").GetDecimal().ShouldBe(-10.25m);
        shift.GetProperty("notes").GetString().ShouldBe("Short");
    }

    [Fact]
    public async Task Owner_sees_every_attempt_to_close()
    {
        var (user, client) = await CashierAsync();
        var id = await OpenedAsync(client, await AddTerminalAsync(), 100m);
        using var refused = await CloseAsync(client, id, 80m);
        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        using var accepted = await CloseAsync(client, id, 100m);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.GetAsync($"{Shifts}/{Text(id)}", Token);

        accepted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var attempts = (await BodyAsync(response)).GetProperty("closeAttempts")
            .EnumerateArray().ToList();
        attempts.Count.ShouldBe(2);
        attempts[0].GetProperty("accepted").GetBoolean().ShouldBeFalse();
        attempts[0].GetProperty("actualCash").GetDecimal().ShouldBe(80m);
        attempts[0].GetProperty("expectedCash").GetDecimal().ShouldBe(100m);
        attempts[0].GetProperty("difference").GetDecimal().ShouldBe(-20m);
        attempts[0].GetProperty("userId").GetInt32().ShouldBe(user.Id);
        attempts[1].GetProperty("accepted").GetBoolean().ShouldBeTrue();
        attempts[1].GetProperty("actualCash").GetDecimal().ShouldBe(100m);
    }

    [Theory]
    [InlineData("-1")]
    [InlineData("0.001")]
    public async Task Counted_amount_must_be_counted_money(string amount)
    {
        var (_, client) = await CashierAsync();
        var id = await OpenedAsync(client, await AddTerminalAsync());
        var value = decimal.Parse(amount, CultureInfo.InvariantCulture);

        using var response = await CloseAsync(client, id, value, "note");

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await RecordsAsync(ActivityActions.ShiftCloseRejected)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Closed_shift_cannot_be_closed_again()
    {
        var (_, client) = await CashierAsync();
        var id = await OpenedAsync(client, await AddTerminalAsync(), 100m);
        using var first = await CloseAsync(client, id, 100m);

        using var second = await CloseAsync(client, id, 50m, "again");

        second.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(second)).ShouldBe(ErrorCodes.ShiftAlreadyClosed);
        (await RecordsAsync(ActivityActions.ShiftClosed)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Cashier_and_terminal_are_free_after_closing()
    {
        var (_, client) = await CashierAsync();
        var key = await AddTerminalAsync();
        var id = await OpenedAsync(client, key, 100m);
        using var closed = await CloseAsync(client, id, 100m);

        using var response = await OpenAsync(client, key);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Cashier_cannot_close_the_shift_of_another()
    {
        var (_, first) = await CashierAsync();
        var (_, second) = await CashierAsync();
        var id = await OpenedAsync(first, await AddTerminalAsync(), 100m);

        using var response = await CloseAsync(second, id, 100m);

        response.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await RecordsAsync(ActivityActions.ShiftClosed)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Owner_closes_the_shift_of_a_cashier()
    {
        var (user, client) = await CashierAsync();
        var id = await OpenedAsync(client, await AddTerminalAsync(), 100m);
        var owner = await ReadyOwnerAsync();
        using var ownerClient = ClientOf(owner);

        using var response = await CloseAsync(ownerClient, id, 100m);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var shift = await BodyAsync(response);
        shift.GetProperty("cashierId").GetInt32().ShouldBe(user.Id);
        shift.GetProperty("closedById").GetInt32().ShouldBe(owner.Id);
    }

    [Fact]
    public async Task Cashier_only_sees_their_own_shifts()
    {
        var (first, firstClient) = await CashierAsync();
        var (second, secondClient) = await CashierAsync();
        var other = await OpenedAsync(firstClient, await AddTerminalAsync());
        var own = await OpenedAsync(secondClient, await AddTerminalAsync());

        using var listed = await secondClient.GetAsync(Shifts, Token);
        using var filtered = await secondClient.GetAsync(
            $"{Shifts}?cashierId={Text(first.Id)}",
            Token);
        using var read = await secondClient.GetAsync($"{Shifts}/{Text(other)}", Token);

        var items = (await BodyAsync(listed)).GetProperty("items").EnumerateArray().ToList();
        var item = items.ShouldHaveSingleItem();
        item.GetProperty("id").GetInt64().ShouldBe(own);
        item.GetProperty("cashierId").GetInt32().ShouldBe(second.Id);
        (await BodyAsync(filtered)).GetProperty("totalCount").GetInt32().ShouldBe(0);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Owner_lists_every_shift_newest_first_with_filters()
    {
        var (first, firstClient) = await CashierAsync();
        var (_, secondClient) = await CashierAsync();
        var key = await AddTerminalAsync();
        var older = await OpenedAsync(firstClient, key, 100m);
        using var closed = await CloseAsync(firstClient, older, 100m);
        Factory.Clock.Advance(TimeSpan.FromMinutes(5));
        var between = Factory.Clock.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        var newer = await OpenedAsync(secondClient, await AddTerminalAsync());
        using var owner = ClientOf(await ReadyOwnerAsync());

        var all = await ListedAsync(owner, string.Empty);
        var open = await ListedAsync(owner, "?status=Open");
        var ofFirst = await ListedAsync(owner, $"?cashierId={Text(first.Id)}");
        var onTerminal = await ListedAsync(owner, $"?terminalId={Text(await TerminalIdAsync(key))}");
        var paged = await ListedAsync(owner, "?page=2&pageSize=1");

        var since = await ListedAsync(owner, $"?from={between}");
        var until = await ListedAsync(owner, $"?to={between}");

        since.ShouldBe([newer], ignoreOrder: false);
        until.ShouldBe([older], ignoreOrder: false);
        all.ShouldBe([newer, older], ignoreOrder: false);
        open.ShouldBe([newer], ignoreOrder: false);
        ofFirst.ShouldBe([older], ignoreOrder: false);
        onTerminal.ShouldBe([older], ignoreOrder: false);
        paged.ShouldBe([older], ignoreOrder: false);
    }

    [Fact]
    public async Task Open_shift_is_found_by_cashier_and_terminal()
    {
        var (user, client) = await CashierAsync();
        var key = await AddTerminalAsync();
        var otherKey = await AddTerminalAsync();
        var id = await OpenedAsync(client, key, 100m);
        var terminalId = await TerminalIdAsync(key);
        var otherTerminalId = await TerminalIdAsync(otherKey);
        var owner = await ReadyOwnerAsync();

        (await FindOpenAsync(owner, user.Id, terminalId)).ShouldBe(id);
        (await FindOpenAsync(owner, user.Id, otherTerminalId)).ShouldBeNull();
        (await FindOpenAsync(owner, owner.Id, terminalId)).ShouldBeNull();

        using var ownerClient = ClientOf(owner);
        using var closed = await CloseAsync(ownerClient, id, 100m);

        (await FindOpenAsync(owner, user.Id, terminalId)).ShouldBeNull();
    }

    private static async Task<List<long>> ListedAsync(HttpClient client, string query)
    {
        using var response = await client.GetAsync($"{Shifts}{query}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return (await BodyAsync(response)).GetProperty("items")
            .EnumerateArray()
            .Select(item => item.GetProperty("id").GetInt64())
            .ToList();
    }

    // Asked the way a request of the owner would ask, so the branch filter lets it through.
    private async Task<long?> FindOpenAsync(User owner, int cashierId, int terminalId)
    {
        await using var scope = CreateScope();
        var identity = new ClaimsIdentity(
            [
                new Claim(TokenClaims.UserId, Text(owner.Id)),
                new Claim(TokenClaims.UserType, nameof(UserType.Owner)),
            ],
            "Test");
        scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext =
            new DefaultHttpContext { User = new ClaimsPrincipal(identity) };

        return await scope.ServiceProvider.GetRequiredService<ShiftReader>()
            .GetOpenShiftIdAsync(cashierId, terminalId, Token);
    }
}
