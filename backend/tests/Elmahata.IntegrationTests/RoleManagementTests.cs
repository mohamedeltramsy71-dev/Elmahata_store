using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Creating, changing and deleting roles.</summary>
[Collection(DatabaseTestGroup.Name)]
public class RoleManagementTests : AccessTest
{
    private const string Roles = "/api/v1/roles";

    public RoleManagementTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Created_role_is_returned_with_its_permissions_and_recorded()
    {
        using var client = await OwnerClientAsync();

        using var response = await PostRoleAsync(
            client,
            " Stock keeper ",
            "Desktop",
            ["Stock.View", "Products.View"]);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var role = await BodyAsync(response);
        var id = role.GetProperty("id").GetInt32();
        response.Headers.Location.ShouldNotBeNull().ToString().ShouldEndWith($"{Roles}/{Text(id)}");
        role.GetProperty("name").GetString().ShouldBe("Stock keeper");
        role.GetProperty("scope").GetString().ShouldBe(nameof(PermissionScope.Desktop));
        role.GetProperty("isSystem").GetBoolean().ShouldBeFalse();
        Codes(await ReadAsync(client, id)).ShouldBe("Products.View,Stock.View");
        var record = (await RecordsAsync(ActivityActions.RoleCreated)).ShouldHaveSingleItem();
        record.EntityType.ShouldBe(ActivityEntityTypes.Role);
        record.EntityId.ShouldBe(Text(id));
        record.NewValues.ShouldNotBeNull().ShouldContain("Stock.View");
    }

    [Fact]
    public async Task Name_is_unique_within_a_scope_in_any_letter_case()
    {
        using var client = await OwnerClientAsync();
        await CreateAsync(client, "Seller");

        using var repeated = await PostRoleAsync(client, "SELLER", "Desktop", ["Sales.View"]);
        using var otherScope = await PostRoleAsync(client, "Seller", "Web", ["WebProducts.View"]);

        repeated.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(repeated)).ShouldBe(ErrorCodes.RoleNameTaken);
        otherScope.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Theory]
    [InlineData("Owner")]
    [InlineData(" owner ")]
    [InlineData("OWNER")]
    public async Task Owner_name_is_reserved(string name)
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Seller");

        using var created = await PostRoleAsync(client, name, "Desktop", ["Sales.View"]);
        using var renamed = await PutRoleAsync(client, id, name, ["Sales.View"]);

        await ShouldRefuseFieldAsync(created, "name");
        await ShouldRefuseFieldAsync(renamed, "name");
    }

    [Fact]
    public async Task Scope_must_be_stated()
    {
        using var client = await OwnerClientAsync();

        using var response = await client.PostAsJsonAsync(
            Roles,
            new { name = "No scope", permissions = new[] { "Sales.View" } },
            Token);

        await ShouldRefuseFieldAsync(response, "scope");
    }

    [Fact]
    public async Task Role_needs_at_least_one_permission()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Seller");

        using var created = await PostRoleAsync(client, "Empty", "Desktop", []);
        using var emptied = await PutRoleAsync(client, id, "Seller", []);

        await ShouldRefuseFieldAsync(created, "permissions");
        await ShouldRefuseFieldAsync(emptied, "permissions");
        Codes(await ReadAsync(client, id)).ShouldBe("Sales.View");
    }

    [Theory]
    [InlineData("WebProducts.View")]
    [InlineData("Users.Manage")]
    [InlineData("Nothing.Here")]
    [InlineData("Sales.View")]
    public async Task Permission_that_does_not_belong_or_repeats_is_refused(string code)
    {
        using var client = await OwnerClientAsync();

        using var response = await PostRoleAsync(client, "Refused", "Desktop", ["Sales.View", code]);

        await ShouldRefuseFieldAsync(response, "permissions");
        (await CountRolesAsync("Refused")).ShouldBe(0);
    }

    [Fact]
    public async Task Owner_roles_are_hidden_and_cannot_be_reached()
    {
        using var client = await OwnerClientAsync();
        var owner = await RoleIdAsync(SystemRoles.Owner, PermissionScope.Desktop);

        using var list = await client.GetAsync(Roles, Token);
        using var read = await client.GetAsync($"{Roles}/{Text(owner)}", Token);
        using var changed = await PutRoleAsync(client, owner, "Owner", ["Sales.View"]);
        using var deleted = await client.DeleteAsync($"{Roles}/{Text(owner)}", Token);

        Names(await BodyAsync(list)).ShouldNotContain(SystemRoles.Owner);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        changed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CountRolesAsync(SystemRoles.Owner)).ShouldBe(2);
    }

    [Fact]
    public async Task List_holds_every_role_or_those_of_one_scope()
    {
        using var client = await OwnerClientAsync();
        using var created = await PostRoleAsync(client, "Editor", "Web", ["WebProducts.View"]);

        using var all = await client.GetAsync(Roles, Token);
        using var web = await client.GetAsync($"{Roles}?scope=Web", Token);

        var names = Names(await BodyAsync(all));
        names.ShouldContain(SystemRoles.Cashier);
        names.ShouldContain("Editor");
        Names(await BodyAsync(web)).ShouldHaveSingleItem().ShouldBe("Editor");
    }

    [Fact]
    public async Task Edit_changes_the_role_and_records_both_states()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Seller");

        using var response = await client.PutAsJsonAsync(
            $"{Roles}/{Text(id)}",
            new
            {
                name = "Senior seller",
                description = "Sells and prints",
                permissions = new[] { "Sales.Print" },
            },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var role = await BodyAsync(response);
        role.GetProperty("name").GetString().ShouldBe("Senior seller");
        role.GetProperty("description").GetString().ShouldBe("Sells and prints");
        Codes(role).ShouldBe("Sales.Print");
        var record = (await RecordsAsync(ActivityActions.RoleUpdated)).ShouldHaveSingleItem();
        record.OldValues.ShouldNotBeNull().ShouldContain("Sales.View");
        record.NewValues.ShouldNotBeNull().ShouldContain("Senior seller");
    }

    [Fact]
    public async Task Edit_without_a_change_records_nothing()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Seller");

        using var response = await PutRoleAsync(client, id, "Seller", ["Sales.View"]);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.RoleUpdated)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Scope_cannot_be_changed()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Seller");

        using var response = await client.PutAsJsonAsync(
            $"{Roles}/{Text(id)}",
            new { name = "Seller", scope = "Web", permissions = new[] { "Sales.View" } },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetProperty("scope").GetString()
            .ShouldBe(nameof(PermissionScope.Desktop));
    }

    [Fact]
    public async Task Cashier_permissions_change_at_once_for_the_users_who_have_it()
    {
        using var client = await OwnerClientAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        var id = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);
        var before = (await ReadAccessAsync(cashier.Id)).ShouldNotBeNull();

        using var response = await PutRoleAsync(client, id, SystemRoles.Cashier, ["Sales.View"]);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var after = (await ReadAccessAsync(cashier.Id)).ShouldNotBeNull();
        before.Has("Sales.Create").ShouldBeTrue();
        after.Has("Sales.Create").ShouldBeFalse();
        after.Has("Sales.View").ShouldBeTrue();
    }

    [Fact]
    public async Task System_role_cannot_be_renamed_or_deleted()
    {
        using var client = await OwnerClientAsync();
        var id = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);

        using var renamed = await PutRoleAsync(client, id, "Seller", ["Sales.View"]);
        using var deleted = await client.DeleteAsync($"{Roles}/{Text(id)}", Token);

        renamed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        deleted.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(renamed)).ShouldBe(ErrorCodes.SystemRoleLocked);
        (await CodeAsync(deleted)).ShouldBe(ErrorCodes.SystemRoleLocked);
    }

    [Fact]
    public async Task Role_of_a_user_cannot_be_deleted_even_when_the_user_is_deactivated()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Seller");
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        await AssignAsync(staff.Id, id);
        await DisableAsync(staff.Id);

        using var response = await client.DeleteAsync($"{Roles}/{Text(id)}", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.RoleInUse);
        (await CountRolesAsync("Seller")).ShouldBe(1);
    }

    [Fact]
    public async Task Unused_role_is_deleted_with_its_permissions_and_recorded()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "Seller");

        using var response = await client.DeleteAsync($"{Roles}/{Text(id)}", Token);
        using var read = await client.GetAsync($"{Roles}/{Text(id)}", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CountRolesAsync("Seller")).ShouldBe(0);
        var record = (await RecordsAsync(ActivityActions.RoleDeleted)).ShouldHaveSingleItem();
        record.EntityId.ShouldBe(Text(id));
        record.OldValues.ShouldNotBeNull().ShouldContain("Sales.View");
        record.NewValues.ShouldBeNull();
    }

    [Fact]
    public async Task Unknown_role_is_not_found()
    {
        using var client = await OwnerClientAsync();

        using var read = await client.GetAsync($"{Roles}/999999", Token);
        using var changed = await PutRoleAsync(client, 999_999, "Seller", ["Sales.View"]);
        using var deleted = await client.DeleteAsync($"{Roles}/999999", Token);

        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        changed.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        deleted.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_the_owner_manages_roles()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = ClientOf(cashier);

        using var list = await client.GetAsync(Roles, Token);
        using var create = await PostRoleAsync(client, "Mine", "Desktop", ["Sales.View"]);

        list.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Codes(JsonElement role) =>
        string.Join(
            ',',
            role.GetProperty("permissions").EnumerateArray().Select(code => code.GetString()));

    private static List<string?> Names(JsonElement roles) =>
        roles.EnumerateArray().Select(role => role.GetProperty("name").GetString()).ToList();

    private static async Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>(Token);

    private static async Task<string?> CodeAsync(HttpResponseMessage response) =>
        (await BodyAsync(response)).GetProperty("code").GetString();

    private static async Task ShouldRefuseFieldAsync(HttpResponseMessage response, string field)
    {
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var errors = (await BodyAsync(response)).GetProperty("errors");
        errors.TryGetProperty(field, out _).ShouldBeTrue();
    }

    private static Task<HttpResponseMessage> PostRoleAsync(
        HttpClient client,
        string name,
        string scope,
        string[] permissions) =>
        client.PostAsJsonAsync(Roles, new { name, scope, permissions }, Token);

    private static Task<HttpResponseMessage> PutRoleAsync(
        HttpClient client,
        int id,
        string name,
        string[] permissions) =>
        client.PutAsJsonAsync($"{Roles}/{Text(id)}", new { name, permissions }, Token);

    // A role of the cashier application with a single permission.
    private static async Task<int> CreateAsync(HttpClient client, string name)
    {
        using var response = await PostRoleAsync(client, name, "Desktop", ["Sales.View"]);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, int id)
    {
        using var response = await client.GetAsync($"{Roles}/{Text(id)}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await BodyAsync(response);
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

    private async Task<int> RoleIdAsync(string name, PermissionScope scope)
    {
        await using var services = CreateScope();
        var role = await services.ServiceProvider.GetRequiredService<AppDbContext>()
            .Roles.SingleAsync(item => item.Name == name && item.Scope == scope, Token);

        return role.Id;
    }

    private async Task<int> CountRolesAsync(string name)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Roles.CountAsync(role => role.Name == name, Token);
    }

    private async Task AssignAsync(int userId, int roleId)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.UserRoles.Add(new UserRole { UserId = userId, RoleId = roleId });
        await context.SaveChangesAsync(Token);
    }

    // The test reads outside any request, so the branch filter is set aside.
    private async Task<List<ActivityLog>> RecordsAsync(string action)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ActivityLogs.IgnoreQueryFilters()
            .Where(record => record.Action == action)
            .ToListAsync(Token);
    }
}
