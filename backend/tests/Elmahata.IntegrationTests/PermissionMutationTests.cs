using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Authorization;
using Elmahata.Domain.Identity;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class PermissionMutationTests(ApiFactory factory) : AccessTest(factory)
{
    private const string Roles = "/api/v1/roles";
    private const string Users = "/api/v1/users";
    private const string WebStaff = "/api/v1/web-admin/staff";
    private const string Sell = "/test/sell";
    private const string Dashboard = "/api/v1/web-admin/dashboard";

    [Fact]
    public async Task Role_permission_edits_affect_all_assigned_staff_without_reissuing_tokens()
    {
        await SeedAsync();
        using var owner = Client(await ReadyOwnerAsync());
        using var first = Client(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));
        using var second = Client(await AddStaffAsync(UserType.DesktopStaff, isCashier: true));
        var roleId = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);

        await ExpectAsync(first, Sell, HttpStatusCode.OK);
        await ExpectAsync(second, Sell, HttpStatusCode.OK);
        await UpdateRoleAsync(owner, roleId, SystemRoles.Cashier, ["Sales.View"], HttpStatusCode.OK);
        await ExpectAsync(first, Sell, HttpStatusCode.Forbidden);
        await ExpectAsync(second, Sell, HttpStatusCode.Forbidden);

        await UpdateRoleAsync(owner, roleId, SystemRoles.Cashier, ["Sales.View", "Sales.Create"], HttpStatusCode.OK);
        await ExpectAsync(first, Sell, HttpStatusCode.OK);
        await ExpectAsync(second, Sell, HttpStatusCode.OK);
    }

    [Fact]
    public async Task User_role_assignment_and_removal_apply_to_the_same_session()
    {
        await SeedAsync();
        using var owner = Client(await ReadyOwnerAsync());
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await db.Users.SingleAsync(row => row.Id == staff.Id, Token);
            stored.BranchId = await db.Branches.Where(row => row.IsMain).Select(row => row.Id).SingleAsync(Token);
            await db.SaveChangesAsync(Token);
            staff.BranchId = stored.BranchId;
        }
        using var client = Client(staff);
        var cashier = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);

        await ExpectAsync(client, Sell, HttpStatusCode.Forbidden);
        await UpdateUserAsync(owner, staff, [cashier], HttpStatusCode.OK);
        await ExpectAsync(client, Sell, HttpStatusCode.OK);
        await UpdateUserAsync(owner, staff, [], HttpStatusCode.OK);
        await ExpectAsync(client, Sell, HttpStatusCode.Forbidden);
        await ExpectAsync(client, "/test/unmarked", HttpStatusCode.OK);
    }

    [Fact]
    public async Task Direct_deny_overrides_roles_and_clearing_overrides_restores_role_permissions()
    {
        await SeedAsync();
        using var owner = Client(await ReadyOwnerAsync());
        var staff = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = Client(staff);
        await ExpectAsync(client, Sell, HttpStatusCode.OK);
        await SetOverridesAsync(owner, Users, staff.Id, [("Sales.Create", "Deny")], HttpStatusCode.OK);
        await ExpectAsync(client, Sell, HttpStatusCode.Forbidden);
        // A mixed valid/invalid update must not clear the existing deny.
        await SetOverridesAsync(owner, Users, staff.Id,
            [("Sales.Create", "Allow"), ("Users.Manage", "Allow")], HttpStatusCode.BadRequest);
        await ExpectAsync(client, Sell, HttpStatusCode.Forbidden);
        await SetOverridesAsync(owner, Users, staff.Id, [], HttpStatusCode.OK);
        await ExpectAsync(client, Sell, HttpStatusCode.OK);
    }

    [Fact]
    public async Task Web_grants_and_revocation_apply_to_the_same_token_and_reject_desktop_permissions()
    {
        await SeedAsync();
        using var owner = Client(await ReadyOwnerAsync());
        var staff = await AddStaffAsync(UserType.WebStaff);
        using var client = Client(staff);
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var store = await db.Branches.SingleAsync(row => row.IsMain, Token);
            db.Add(new WebStoreSettings { BranchId = store.Id, Enabled = true });
            await db.SaveChangesAsync(Token);
        }

        await ExpectAsync(client, Dashboard, HttpStatusCode.Forbidden);
        await SetOverridesAsync(owner, WebStaff, staff.Id, [("WebDashboard.View", "Allow")], HttpStatusCode.OK);
        await ExpectAsync(client, Dashboard, HttpStatusCode.OK);
        await SetOverridesAsync(owner, WebStaff, staff.Id, [("Sales.Create", "Allow")], HttpStatusCode.BadRequest);
        await ExpectAsync(client, Dashboard, HttpStatusCode.OK);
        await ExpectAsync(client, Sell, HttpStatusCode.Forbidden);
        await SetOverridesAsync(owner, WebStaff, staff.Id, [], HttpStatusCode.OK);
        await ExpectAsync(client, Dashboard, HttpStatusCode.Forbidden);
    }

    [Theory]
    [InlineData(UserType.DesktopStaff)]
    [InlineData(UserType.WebStaff)]
    public async Task Staff_cannot_escalate_self_or_other_users_by_mutating_roles_or_overrides(UserType type)
    {
        await SeedAsync();
        using var owner = Client(await ReadyOwnerAsync());
        var staff = await AddStaffAsync(type);
        var other = await AddStaffAsync(type);
        var role = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);
        var ownerRole = await RoleIdAsync(SystemRoles.Owner, PermissionScope.Desktop);
        // Corrupt direct grant deliberately: effective permissions must still exclude owner-only codes.
        await SetPermissionAsync(staff.Id, "Users.Manage", PermissionEffect.Allow);
        using var client = Client(staff);
        await UpdateUserAsync(client, staff, [ownerRole], HttpStatusCode.Forbidden);
        await UpdateUserAsync(client, other, [role], HttpStatusCode.Forbidden);
        await SetOverridesAsync(client, Users, staff.Id, [("Users.Manage", "Allow")], HttpStatusCode.Forbidden);
        await SetOverridesAsync(client, Users, other.Id, [("Sales.Create", "Allow")], HttpStatusCode.Forbidden);
        await SetOverridesAsync(client, WebStaff, staff.Id, [("WebDashboard.View", "Allow")], HttpStatusCode.Forbidden);
        await UpdateRoleAsync(client, role, SystemRoles.Cashier, ["Sales.View"], HttpStatusCode.Forbidden);
        using var deleted = await client.DeleteAsync($"{Roles}/{role}", Token);
        deleted.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var roleResponse = await owner.GetAsync($"{Roles}/{role}", Token);
        roleResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await roleResponse.Content.ReadFromJsonAsync<JsonElement>(Token);
        body.GetProperty("permissions").EnumerateArray().Select(item => item.GetString()).ShouldContain("Sales.Create");
        (await ReadAccessAsync(staff.Id)).ShouldNotBeNull().Permissions.ShouldBeEmpty();
        (await ReadAccessAsync(other.Id)).ShouldNotBeNull().Permissions.ShouldBeEmpty();
        await ExpectAsync(client, "/test/manage-users", HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Owner_cannot_assign_reserved_roles_or_cross_scope_permissions_and_invalid_edits_are_atomic()
    {
        await SeedAsync();
        using var owner = Client(await ReadyOwnerAsync());
        var staff = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = Client(staff);
        var role = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);
        var ownerRole = await RoleIdAsync(SystemRoles.Owner, PermissionScope.Desktop);
        var webOwnerRole = await RoleIdAsync(SystemRoles.Owner, PermissionScope.Web);

        await UpdateRoleAsync(owner, role, SystemRoles.Cashier, ["Sales.View", "Users.Manage"], HttpStatusCode.BadRequest);
        await UpdateRoleAsync(owner, role, SystemRoles.Cashier, ["Sales.View", "WebDashboard.View"], HttpStatusCode.BadRequest);
        await UpdateUserAsync(owner, staff, [ownerRole], HttpStatusCode.BadRequest);
        await UpdateUserAsync(owner, staff, [webOwnerRole], HttpStatusCode.BadRequest);
        await ExpectAsync(client, Sell, HttpStatusCode.OK);
        await ExpectAsync(client, "/test/manage-users", HttpStatusCode.Forbidden);
        var access = (await ReadAccessAsync(staff.Id)).ShouldNotBeNull();
        access.Permissions.ShouldNotContain("WebDashboard.View");
        access.Permissions.ShouldNotContain("Users.Manage");
    }

    private HttpClient Client(User user)
    {
        var token = StaffTestSession.Issue(Factory.Services, user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);
        return client;
    }

    private async Task<int> RoleIdAsync(string name, PermissionScope scope)
    {
        await using var services = CreateScope();
        return await services.ServiceProvider.GetRequiredService<AppDbContext>().Roles
            .Where(row => row.Name == name && row.Scope == scope).Select(row => row.Id).SingleAsync(Token);
    }

    private static async Task ExpectAsync(HttpClient client, string route, HttpStatusCode expected)
    {
        using var response = await client.GetAsync(route, Token);
        response.StatusCode.ShouldBe(expected);
    }

    private static async Task UpdateRoleAsync(HttpClient client, int id, string name, string[] permissions, HttpStatusCode expected)
    {
        using var response = await client.PutAsJsonAsync($"{Roles}/{id}", new { name, permissions }, Token);
        response.StatusCode.ShouldBe(expected);
    }

    private static async Task UpdateUserAsync(HttpClient client, User user, int[] roleIds, HttpStatusCode expected)
    {
        using var response = await client.PutAsJsonAsync($"{Users}/{user.Id}", new { fullName = user.FullName, user.BranchId, roleIds }, Token);
        response.StatusCode.ShouldBe(expected);
    }

    private static async Task SetOverridesAsync(HttpClient client, string root, int id,
        (string Code, string Effect)[] overrides, HttpStatusCode expected)
    {
        using var response = await client.PutAsJsonAsync($"{root}/{id}/permissions",
            new { permissions = overrides.Select(item => new { code = item.Code, effect = item.Effect }) }, Token);
        response.StatusCode.ShouldBe(expected);
    }
}
