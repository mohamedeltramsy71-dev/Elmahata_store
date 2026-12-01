using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>What the tests of terminals and shifts share.</summary>
public abstract class ShiftTestBase : AccessTest
{
    protected const string Terminals = "/api/v1/terminals";
    protected const string Shifts = "/api/v1/shifts";

    protected ShiftTestBase(ApiFactory factory)
        : base(factory)
    {
    }

    protected static string Text(long value) => value.ToString(CultureInfo.InvariantCulture);

    protected static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    protected static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await BodyAsync(response)).GetProperty("code").GetString();

    protected static Task<HttpResponseMessage> OpenAsync(
        HttpClient client,
        string machineKey,
        decimal openingCash = 100m) =>
        client.PostAsJsonAsync($"{Shifts}/open", new { machineKey, openingCash }, Token);

    protected static Task<HttpResponseMessage> CloseAsync(
        HttpClient client,
        long shiftId,
        decimal actualCash,
        string? notes = null) =>
        client.PostAsJsonAsync(
            $"{Shifts}/{Text(shiftId)}/close",
            new { actualCash, notes },
            Token);

    protected static async Task<long> OpenedAsync(
        HttpClient client,
        string machineKey,
        decimal openingCash = 100m)
    {
        using var response = await OpenAsync(client, machineKey, openingCash);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt64();
    }

    protected async Task<HttpClient> OwnerClientAsync()
    {
        await SeedAsync();

        return ClientOf(await ReadyOwnerAsync());
    }

    // A cashier who works in the branch, with the client signed in as that cashier.
    protected async Task<(User User, HttpClient Client)> CashierAsync(int? branchId = null)
    {
        await SeedAsync();
        var added = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        var target = branchId ?? await MainBranchIdAsync();

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await context.Users.SingleAsync(item => item.Id == added.Id, Token);
        user.BranchId = target;
        await context.SaveChangesAsync(Token);

        return (user, ClientOf(user));
    }

    protected HttpClient ClientOf(User user)
    {
        var token = Factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }

    protected async Task<int> MainBranchIdAsync()
    {
        await using var scope = CreateScope();
        var branch = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Branches.SingleAsync(item => item.IsMain, Token);

        return branch.Id;
    }

    protected async Task<int> AddBranchAsync(string name, bool isActive = true)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = name, IsActive = isActive };
        context.Branches.Add(branch);
        await context.SaveChangesAsync(Token);

        return branch.Id;
    }

    // Returns the machine key of a new terminal.
    protected async Task<string> AddTerminalAsync(int? branchId = null, bool isActive = true)
    {
        await SeedAsync();
        var target = branchId ?? await MainBranchIdAsync();
        var key = Guid.NewGuid().ToString("N");

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Terminals.Add(new Terminal
        {
            BranchId = target,
            Name = "Counter",
            MachineKey = key,
            IsActive = isActive,
        });
        await context.SaveChangesAsync(Token);

        return key;
    }

    protected async Task<int> TerminalIdAsync(string machineKey)
    {
        await using var scope = CreateScope();
        var terminal = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Terminals.IgnoreQueryFilters()
            .SingleAsync(item => item.MachineKey == machineKey, Token);

        return terminal.Id;
    }

    protected async Task<List<ActivityLog>> RecordsAsync(string action)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ActivityLogs.IgnoreQueryFilters()
            .Where(record => record.Action == action)
            .ToListAsync(Token);
    }
}
