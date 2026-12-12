using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Printing;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Listing, creating and changing branches.</summary>
[Collection(DatabaseTestGroup.Name)]
public class BranchTests : AccessTest
{
    private const string Branches = "/api/v1/branches";

    public BranchTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Created_branch_is_returned_and_recorded()
    {
        using var client = await OwnerClientAsync();

        using var response = await client.PostAsJsonAsync(
            Branches,
            new { name = " Damietta ", address = "Main street", phone = "  " },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var branch = await BodyAsync(response);
        var id = branch.GetProperty("id").GetInt32();
        response.Headers.Location.ShouldNotBeNull().ToString().ShouldEndWith($"{Branches}/{Text(id)}");
        branch.GetProperty("name").GetString().ShouldBe("Damietta");
        branch.GetProperty("address").GetString().ShouldBe("Main street");
        branch.GetProperty("phone").ValueKind.ShouldBe(JsonValueKind.Null);
        branch.GetProperty("isMain").GetBoolean().ShouldBeFalse();
        branch.GetProperty("isActive").GetBoolean().ShouldBeTrue();
        var record = (await RecordsAsync(ActivityActions.BranchCreated)).ShouldHaveSingleItem();
        record.EntityType.ShouldBe(ActivityEntityTypes.Branch);
        record.EntityId.ShouldBe(Text(id));
        record.NewValues.ShouldNotBeNull().ShouldContain("Damietta");
    }

    [Fact]
    public async Task New_branch_has_its_print_templates_and_numbering()
    {
        using var client = await OwnerClientAsync();

        var id = await CreateAsync(client, "Damietta");

        await ShouldHaveInitialDataAsync(id);
    }

    [Fact]
    public async Task New_branch_has_no_settings_of_its_own()
    {
        using var client = await OwnerClientAsync();

        var id = await CreateAsync(client, "Damietta");

        await using var scope = CreateScope();
        var count = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .AppSettings.IgnoreQueryFilters()
            .CountAsync(setting => setting.BranchId == id, Token);
        count.ShouldBe(0);
    }

    [Fact]
    public async Task Seeding_gives_the_main_branch_its_numbering_once()
    {
        await SeedAsync();
        await SeedAsync();

        var sequences = await SequencesAsync(await MainBranchIdAsync());

        sequences.Count.ShouldBe(Enum.GetValues<DocumentType>().Length);
    }

    [Fact]
    public async Task Staff_allowed_to_change_settings_can_create_a_branch_with_its_data()
    {
        await SeedAsync();
        var staff = await AddBranchStaffAsync(await MainBranchIdAsync());
        await SetPermissionAsync(staff.Id, "Settings.Update", PermissionEffect.Allow);
        using var client = ClientOf(staff);

        var id = await CreateAsync(client, "Damietta");

        await ShouldHaveInitialDataAsync(id);
    }

    [Fact]
    public async Task Viewing_does_not_allow_changes()
    {
        await SeedAsync();
        var main = await MainBranchIdAsync();
        var staff = await AddBranchStaffAsync(main);
        await SetPermissionAsync(staff.Id, "Settings.View", PermissionEffect.Allow);
        using var client = ClientOf(staff);

        using var list = await client.GetAsync(Branches, Token);
        using var create = await PostAsync(client, "Damietta");
        using var update = await PutAsync(client, main, "Renamed", isActive: true);

        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        update.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Staff_without_the_permission_cannot_see_branches()
    {
        await SeedAsync();
        var staff = await AddBranchStaffAsync(await MainBranchIdAsync());
        using var client = ClientOf(staff);

        using var list = await client.GetAsync(Branches, Token);

        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task List_starts_with_the_main_branch()
    {
        using var client = await OwnerClientAsync();
        await CreateAsync(client, "AAA");

        using var response = await client.GetAsync(Branches, Token);

        var branches = (await BodyAsync(response)).EnumerateArray().ToList();
        branches.Count.ShouldBe(2);
        branches[0].GetProperty("isMain").GetBoolean().ShouldBeTrue();
        branches[1].GetProperty("name").GetString().ShouldBe("AAA");
    }

    [Fact]
    public async Task Name_is_unique()
    {
        using var client = await OwnerClientAsync();
        await CreateAsync(client, "Damietta");
        var other = await CreateAsync(client, "Mansoura");

        using var created = await PostAsync(client, "Damietta");
        using var renamed = await PutAsync(client, other, "Damietta", isActive: true);

        created.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        renamed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(created)).ShouldBe(ErrorCodes.BranchNameTaken);
        (await CodeAsync(renamed)).ShouldBe(ErrorCodes.BranchNameTaken);
    }

    [Fact]
    public async Task Edit_changes_the_branch_and_records_both_states()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Damietta");

        using var response = await client.PutAsJsonAsync(
            $"{Branches}/{Text(id)}",
            new { name = "New Damietta", phone = "0100", isActive = true },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var branch = await BodyAsync(response);
        branch.GetProperty("name").GetString().ShouldBe("New Damietta");
        branch.GetProperty("phone").GetString().ShouldBe("0100");
        var record = (await RecordsAsync(ActivityActions.BranchUpdated)).ShouldHaveSingleItem();
        record.OldValues.ShouldNotBeNull().ShouldContain("Damietta");
        record.NewValues.ShouldNotBeNull().ShouldContain("New Damietta");
    }

    [Fact]
    public async Task Edit_without_a_change_records_nothing()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Damietta");

        using var response = await PutAsync(client, id, "Damietta", isActive: true);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.BranchUpdated)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Active_state_must_be_stated()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Damietta");

        using var response = await client.PutAsJsonAsync(
            $"{Branches}/{Text(id)}",
            new { name = "Damietta" },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("errors")
            .TryGetProperty("isActive", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Main_branch_cannot_be_deactivated()
    {
        using var client = await OwnerClientAsync();

        using var response = await PutAsync(client, await MainBranchIdAsync(), "Main", isActive: false);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.MainBranchProtected);
    }

    [Fact]
    public async Task Branch_with_active_staff_cannot_be_deactivated()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Damietta");
        await AddBranchStaffAsync(id);

        using var response = await PutAsync(client, id, "Damietta", isActive: false);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.BranchHasActiveUsers);
    }

    [Fact]
    public async Task Branch_with_an_open_shift_cannot_be_deactivated()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Damietta");
        var staff = await AddBranchStaffAsync(id);
        await DisableAsync(staff.Id);
        await OpenShiftAsync(id, staff.Id);

        using var response = await PutAsync(client, id, "Damietta", isActive: false);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.BranchHasOpenShift);
    }

    [Fact]
    public async Task Branch_whose_staff_are_deactivated_can_be_deactivated_and_activated_again()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Damietta");
        var staff = await AddBranchStaffAsync(id);
        await DisableAsync(staff.Id);

        using var deactivated = await PutAsync(client, id, "Damietta", isActive: false);
        using var activated = await PutAsync(client, id, "Damietta", isActive: true);

        deactivated.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(deactivated)).GetProperty("isActive").GetBoolean().ShouldBeFalse();
        activated.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(activated)).GetProperty("isActive").GetBoolean().ShouldBeTrue();
    }

    [Fact]
    public async Task Unknown_branch_is_not_found()
    {
        using var client = await OwnerClientAsync();

        using var read = await client.GetAsync($"{Branches}/999999", Token);
        using var changed = await PutAsync(client, 999_999, "Damietta", isActive: true);

        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        changed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await BodyAsync(response)).GetProperty("code").GetString();

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string name) =>
        client.PostAsJsonAsync(Branches, new { name }, Token);

    private static Task<HttpResponseMessage> PutAsync(
        HttpClient client,
        int id,
        string name,
        bool isActive) =>
        client.PutAsJsonAsync($"{Branches}/{Text(id)}", new { name, isActive }, Token);

    private static async Task<int> CreateAsync(HttpClient client, string name)
    {
        using var response = await PostAsync(client, name);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private async Task<HttpClient> OwnerClientAsync()
    {
        await SeedAsync();

        return ClientOf(await ReadyOwnerAsync());
    }

    private HttpClient ClientOf(User user)
    {
        var token = Factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }

    // A cashier application employee who belongs to the branch.
    private async Task<User> AddBranchStaffAsync(int branchId)
    {
        var added = await AddStaffAsync(UserType.DesktopStaff);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await context.Users.SingleAsync(item => item.Id == added.Id, Token);
        user.BranchId = branchId;
        await context.SaveChangesAsync(Token);

        return user;
    }

    private async Task<int> MainBranchIdAsync()
    {
        await using var scope = CreateScope();
        var branch = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Branches.SingleAsync(item => item.IsMain, Token);

        return branch.Id;
    }

    private async Task OpenShiftAsync(int branchId, int cashierId)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var terminal = new Terminal
        {
            BranchId = branchId,
            Name = "Counter",
            MachineKey = Guid.NewGuid().ToString("N"),
        };
        context.Terminals.Add(terminal);
        await context.SaveChangesAsync(Token);
        context.Shifts.Add(Shift.Open(
            branchId,
            terminal.Id,
            cashierId,
            Factory.Clock.UtcNow,
            openingCash: 0));
        await context.SaveChangesAsync(Token);
    }

    // The test reads outside any request, so the branch filter is set aside.
    private async Task ShouldHaveInitialDataAsync(int branchId)
    {
        await using (var scope = CreateScope())
        {
            var kinds = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
                .ExpenseCategories.IgnoreQueryFilters()
                .Where(c => c.BranchId == branchId && c.IsActive)
                .Select(c => c.SystemKind)
                .ToListAsync(Token);
            kinds.ShouldBe(new ExpenseKind?[] { ExpenseKind.TransferFee, ExpenseKind.Salary }, ignoreOrder: true);

            var profiles = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
                .PrintProfiles.IgnoreQueryFilters()
                .Where(profile => profile.BranchId == branchId)
                .ToListAsync(Token);

            profiles.Count.ShouldBe(2);
            profiles.Count(profile => profile.Kind == PrintKind.Receipt && profile.IsDefault)
                .ShouldBe(1);
            profiles.Count(profile => profile.Kind == PrintKind.BarcodeLabel && profile.IsDefault)
                .ShouldBe(1);
        }

        var sequences = await SequencesAsync(branchId);
        sequences.Count.ShouldBe(Enum.GetValues<DocumentType>().Length);
        sequences.Count(sequence => sequence.Year == 0 && sequence.LastNumber == 0)
            .ShouldBe(sequences.Count);
    }

    private async Task<List<DocumentSequence>> SequencesAsync(int branchId)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .DocumentSequences
            .Where(sequence => sequence.BranchId == branchId)
            .ToListAsync(Token);
    }

    private async Task<List<ActivityLog>> RecordsAsync(string action)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ActivityLogs.IgnoreQueryFilters()
            .Where(record => record.Action == action)
            .ToListAsync(Token);
    }
}
