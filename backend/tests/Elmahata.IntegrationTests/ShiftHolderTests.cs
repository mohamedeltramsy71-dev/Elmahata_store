using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Common;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>An open shift ties its cashier to the account and the branch.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ShiftHolderTests : ShiftTestBase
{
    private const string Users = "/api/v1/users";

    public ShiftHolderTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Cashier_with_an_open_shift_cannot_be_deactivated()
    {
        var (user, cashier) = await CashierAsync();
        var shiftId = await OpenedAsync(cashier, await AddTerminalAsync(), 100m);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var refused = await DeactivateAsync(owner, user.Id);
        using var closed = await CloseAsync(owner, shiftId, 100m);
        using var accepted = await DeactivateAsync(owner, user.Id);

        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(refused)).ShouldBe(ErrorCodes.UserHasOpenShift);
        accepted.IsSuccessStatusCode.ShouldBeTrue();
    }

    [Fact]
    public async Task Cashier_with_an_open_shift_cannot_move_to_another_branch()
    {
        var (user, cashier) = await CashierAsync();
        await OpenedAsync(cashier, await AddTerminalAsync(), 100m);
        var branchId = await AddBranchAsync("Damietta");
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.PutAsJsonAsync(
            $"{Users}/{Text(user.Id)}",
            new { fullName = "Moved", branchId, roleIds = Array.Empty<int>() },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.UserHasOpenShift);
    }

    [Fact]
    public async Task Cashier_with_an_open_shift_can_still_be_edited()
    {
        var (user, cashier) = await CashierAsync();
        await OpenedAsync(cashier, await AddTerminalAsync(), 100m);
        using var owner = ClientOf(await ReadyOwnerAsync());

        using var response = await owner.PutAsJsonAsync(
            $"{Users}/{Text(user.Id)}",
            new { fullName = "Renamed", roleIds = Array.Empty<int>() },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static Task<HttpResponseMessage> DeactivateAsync(HttpClient client, int userId) =>
        client.PostAsync(new Uri($"{Users}/{Text(userId)}/deactivate", UriKind.Relative), null, Token);
}
