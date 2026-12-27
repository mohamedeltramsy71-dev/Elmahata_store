using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Users;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Creating, changing and stopping staff accounts.</summary>
[Collection(DatabaseTestGroup.Name)]
public class UserManagementTests : AccessTest
{
    private const string Users = "/api/v1/users";
    private const string Login = "/api/v1/auth/login";
    private const string Refresh = "/api/v1/auth/refresh";
    private const string Me = "/api/v1/auth/me";

    // Generated, so no password is stored in the repository.
    private readonly string _password = $"Aa1-{Guid.NewGuid():N}";
    private readonly string _wrongPassword = $"Cc3-{Guid.NewGuid():N}";

    public UserManagementTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Created_staff_signs_in_with_the_temporary_password_and_must_change_it()
    {
        using var client = await OwnerClientAsync();
        var cashier = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);

        using var response = await client.PostAsJsonAsync(
            Users,
            new
            {
                fullName = " Ahmed Ali ",
                userName = "  Ahmed.Ali ",
                userType = "DesktopStaff",
                roleIds = new[] { cashier },
            },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await BodyAsync(response);
        var user = body.GetProperty("user");
        var id = user.GetProperty("id").GetInt32();
        response.Headers.Location.ShouldNotBeNull().ToString().ShouldEndWith($"{Users}/{Text(id)}");
        user.GetProperty("fullName").GetString().ShouldBe("Ahmed Ali");
        user.GetProperty("userName").GetString().ShouldBe("ahmed.ali");
        user.GetProperty("branchId").GetInt32().ShouldBe(await MainBranchIdAsync());
        user.GetProperty("mustChangePassword").GetBoolean().ShouldBeTrue();
        user.GetProperty("roles").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("id").GetInt32().ShouldBe(cashier);
        var password = body.GetProperty("temporaryPassword").GetString().ShouldNotBeNull();
        using var anonymous = Factory.CreateClient();
        using var signIn = await LoginAsync(anonymous, "ahmed.ali", password);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadAccessAsync(id)).ShouldNotBeNull().Has("Sales.Create").ShouldBeTrue();
    }

    [Fact]
    public async Task No_role_is_given_unless_it_is_chosen()
    {
        using var client = await OwnerClientAsync();

        var id = await CreateAsync(client, "no.role");

        var user = await ReadAsync(client, id);
        user.GetProperty("roles").GetArrayLength().ShouldBe(0);
        (await ReadAccessAsync(id)).ShouldNotBeNull().Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task User_name_in_use_is_refused_in_any_letter_case()
    {
        using var client = await OwnerClientAsync();
        await CreateAsync(client, "samir");

        using var response = await PostUserAsync(client, " SAMIR ", "DesktopStaff");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.UserNameTaken);
    }

    [Fact]
    public async Task Email_of_another_account_is_refused()
    {
        using var client = await OwnerClientAsync();
        await CreateAsync(client, "first", email: "staff@example.com");

        using var response = await PostUserAsync(
            client,
            "second",
            "DesktopStaff",
            email: "staff@example.com");

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.EmailTaken);
    }

    [Fact]
    public async Task Owner_cannot_be_created()
    {
        using var client = await OwnerClientAsync();

        using var response = await PostUserAsync(client, "second.owner", "Owner");

        await ShouldRefuseFieldAsync(response, "userType");
        (await CountUsersAsync(UserType.Owner)).ShouldBe(1);
    }

    [Fact]
    public async Task Invalid_email_is_refused()
    {
        using var client = await OwnerClientAsync();

        using var response = await PostUserAsync(
            client,
            "bad.email",
            "DesktopStaff",
            email: "not-an-email");

        await ShouldRefuseFieldAsync(response, "email");
    }

    [Fact]
    public async Task Role_must_exist_fit_the_staff_type_and_not_be_the_owner_role()
    {
        using var client = await OwnerClientAsync();
        var cashier = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);
        var owner = await RoleIdAsync(SystemRoles.Owner, PermissionScope.Desktop);

        using var ownerRole = await PostUserAsync(client, "one", "DesktopStaff", roleIds: [owner]);
        using var wrongScope = await PostUserAsync(client, "two", "WebStaff", roleIds: [cashier]);
        using var unknown = await PostUserAsync(client, "three", "DesktopStaff", roleIds: [999_999]);

        await ShouldRefuseFieldAsync(ownerRole, "roleIds");
        await ShouldRefuseFieldAsync(wrongScope, "roleIds");
        await ShouldRefuseFieldAsync(unknown, "roleIds");
        (await CountUsersAsync(UserType.DesktopStaff)).ShouldBe(0);
        (await CountUsersAsync(UserType.WebStaff)).ShouldBe(0);
    }

    [Fact]
    public async Task Website_staff_has_no_branch()
    {
        using var client = await OwnerClientAsync();
        var main = await MainBranchIdAsync();

        using var withBranch = await PostUserAsync(client, "web.one", "WebStaff", branchId: main);
        var id = await CreateAsync(client, "web.two", "WebStaff");

        await ShouldRefuseFieldAsync(withBranch, "branchId");
        (await ReadAsync(client, id)).GetProperty("branchId").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Shop_staff_branch_must_exist_and_be_active()
    {
        using var client = await OwnerClientAsync();
        var open = await AddBranchAsync("Open", isActive: true);
        var closed = await AddBranchAsync("Closed", isActive: false);

        using var unknown = await PostUserAsync(client, "one", "DesktopStaff", branchId: 999_999);
        using var inactive = await PostUserAsync(client, "two", "DesktopStaff", branchId: closed);
        using var accepted = await PostUserAsync(client, "three", "DesktopStaff", branchId: open);

        await ShouldRefuseFieldAsync(unknown, "branchId");
        await ShouldRefuseFieldAsync(inactive, "branchId");
        accepted.StatusCode.ShouldBe(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Edit_changes_the_details_and_roles_and_records_both_states()
    {
        using var client = await OwnerClientAsync();
        var cashier = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);
        var id = await CreateAsync(client, "mona");
        var branch = await AddBranchAsync("Second", isActive: true);

        using var response = await client.PutAsJsonAsync(
            $"{Users}/{Text(id)}",
            new
            {
                fullName = "Mona Hassan",
                email = "mona@example.com",
                phoneNumber = "01000000000",
                branchId = branch,
                roleIds = new[] { cashier },
            },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var user = await BodyAsync(response);
        user.GetProperty("fullName").GetString().ShouldBe("Mona Hassan");
        user.GetProperty("email").GetString().ShouldBe("mona@example.com");
        user.GetProperty("phoneNumber").GetString().ShouldBe("01000000000");
        user.GetProperty("branchId").GetInt32().ShouldBe(branch);
        user.GetProperty("roles").GetArrayLength().ShouldBe(1);
        var record = (await RecordsAsync(ActivityActions.UserUpdated)).ShouldHaveSingleItem();
        record.EntityId.ShouldBe(Text(id));
        record.OldValues.ShouldNotBeNull().ShouldContain("Test Person");
        record.NewValues.ShouldNotBeNull().ShouldContain("Mona Hassan");
        record.NewValues.ShouldNotBeNull().ShouldContain(SystemRoles.Cashier);
    }

    [Fact]
    public async Task Edit_without_a_change_records_nothing()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "same");

        using var response = await client.PutAsJsonAsync(
            $"{Users}/{Text(id)}",
            new { fullName = "Test Person", roleIds = Array.Empty<int>() },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.UserUpdated)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Edit_must_state_the_roles()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "keeps.roles");

        using var response = await client.PutAsJsonAsync(
            $"{Users}/{Text(id)}",
            new { fullName = "Changed" },
            Token);

        await ShouldRefuseFieldAsync(response, "roleIds");
    }

    [Fact]
    public async Task User_name_and_type_cannot_be_changed()
    {
        using var client = await OwnerClientAsync();
        var id = await CreateAsync(client, "fixed.name");

        using var response = await client.PutAsJsonAsync(
            $"{Users}/{Text(id)}",
            new
            {
                fullName = "Renamed",
                userName = "other.name",
                userType = "Owner",
                roleIds = Array.Empty<int>(),
            },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var user = await BodyAsync(response);
        user.GetProperty("userName").GetString().ShouldBe("fixed.name");
        user.GetProperty("userType").GetString().ShouldBe(nameof(UserType.DesktopStaff));
    }

    [Fact]
    public async Task Owner_can_change_only_their_own_details()
    {
        var owner = await ReadyAccountAsync();
        using var client = ClientOf(owner);
        var cashier = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);
        var main = await MainBranchIdAsync();
        var address = $"{Users}/{Text(owner.Id)}";

        using var details = await client.PutAsJsonAsync(
            address,
            new { fullName = "Shop Owner", roleIds = Array.Empty<int>() },
            Token);
        using var roles = await client.PutAsJsonAsync(
            address,
            new { fullName = "Shop Owner", roleIds = new[] { cashier } },
            Token);
        using var branch = await client.PutAsJsonAsync(
            address,
            new { fullName = "Shop Owner", branchId = main, roleIds = Array.Empty<int>() },
            Token);

        details.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(details)).GetProperty("fullName").GetString().ShouldBe("Shop Owner");
        roles.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        branch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(branch)).ShouldBe(ErrorCodes.OwnerProtected);
    }

    [Fact]
    public async Task Nobody_deactivates_their_own_account()
    {
        var owner = await ReadyAccountAsync();
        using var client = ClientOf(owner);

        using var response = await client.PostAsync($"{Users}/{Text(owner.Id)}/deactivate", null, Token);

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe(ErrorCodes.CannotDeactivateSelf);
        (await ReadUserAsync(owner.Id)).IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task Owner_cannot_be_deactivated_by_anyone()
    {
        var owner = await ReadyAccountAsync();
        await using var scope = CreateScope();

        // Only the owner reaches the endpoint, so the rule is checked on the service itself.
        var service = ActivatorUtilities.CreateInstance<UserService>(
            scope.ServiceProvider,
            new SomeoneElse(owner.Id + 1000));
        var result = await service.DeactivateAsync(owner.Id, Token);

        result.Error.ShouldNotBeNull().Code.ShouldBe(ErrorCodes.OwnerProtected);
        (await ReadUserAsync(owner.Id)).IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task Owner_password_and_permissions_are_protected()
    {
        var owner = await ReadyAccountAsync();
        using var client = ClientOf(owner);
        var address = $"{Users}/{Text(owner.Id)}";

        using var reset = await client.PostAsync($"{address}/reset-password", null, Token);
        using var permissions = await client.PutAsJsonAsync(
            $"{address}/permissions",
            new { permissions = Array.Empty<object>() },
            Token);

        reset.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        permissions.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(reset)).ShouldBe(ErrorCodes.OwnerProtected);
    }

    [Fact]
    public async Task Deactivation_refuses_the_user_at_once_and_ends_the_sessions()
    {
        using var owner = await OwnerClientAsync();
        var staff = await AddPersonAsync();
        using var client = Factory.CreateClient();
        var session = await SignInAsync(client, staff.UserName, _password);
        using var staffClient = Factory.CreateClient();
        staffClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", session.AccessToken);

        using var deactivated = await owner.PostAsync($"{Users}/{Text(staff.Id)}/deactivate", null, Token);
        using var me = await staffClient.GetAsync(Me, Token);
        using var refreshed = await RefreshAsync(client, session.RefreshToken);

        deactivated.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        me.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Activation_allows_signing_in_again_but_keeps_old_sessions_ended()
    {
        using var owner = await OwnerClientAsync();
        var staff = await AddPersonAsync();
        using var client = Factory.CreateClient();
        var session = await SignInAsync(client, staff.UserName, _password);
        var address = $"{Users}/{Text(staff.Id)}";

        using var deactivated = await owner.PostAsync($"{address}/deactivate", null, Token);
        using var activated = await owner.PostAsync($"{address}/activate", null, Token);
        using var previousClient = Factory.CreateClient();
        previousClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        using var previousAccess = await previousClient.GetAsync(Me, Token);
        previousAccess.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var refreshed = await RefreshAsync(client, session.RefreshToken);
        using var signIn = await LoginAsync(client, staff.UserName, _password);

        activated.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        signIn.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Repeating_a_state_change_records_it_once()
    {
        using var owner = await OwnerClientAsync();
        var staff = await AddPersonAsync();
        var address = $"{Users}/{Text(staff.Id)}";

        foreach (var action in new[] { "deactivate", "deactivate", "activate", "activate" })
        {
            using var response = await owner.PostAsync($"{address}/{action}", null, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        }

        (await RecordsAsync(ActivityActions.UserDeactivated)).ShouldHaveSingleItem();
        (await RecordsAsync(ActivityActions.UserActivated)).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task Reset_replaces_the_password_ends_a_lock_and_ends_the_sessions()
    {
        using var owner = await OwnerClientAsync();
        var staff = await AddPersonAsync();
        using var client = Factory.CreateClient();
        var session = await SignInAsync(client, staff.UserName, _password);

        for (var attempt = 0; attempt < LockoutPolicy.MaxFailedAttempts; attempt++)
        {
            using var failed = await LoginAsync(client, staff.UserName, _wrongPassword);
        }

        using var reset = await owner.PostAsync($"{Users}/{Text(staff.Id)}/reset-password", null, Token);
        using var previousClient = Factory.CreateClient();
        previousClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        using var previousAccess = await previousClient.GetAsync(Me, Token);
        previousAccess.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        reset.StatusCode.ShouldBe(HttpStatusCode.OK);
        var password = (await BodyAsync(reset)).GetProperty("temporaryPassword").GetString()
            .ShouldNotBeNull();
        using var refreshed = await RefreshAsync(client, session.RefreshToken);
        using var oldPassword = await LoginAsync(client, staff.UserName, _password);
        using var newPassword = await LoginAsync(client, staff.UserName, password);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        oldPassword.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        newPassword.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await ReadUserAsync(staff.Id)).MustChangePassword.ShouldBeTrue();
    }

    [Fact]
    public async Task Temporary_passwords_never_reach_the_activity_log()
    {
        using var owner = await OwnerClientAsync();
        using var created = await PostUserAsync(owner, "secretive", "DesktopStaff");
        var body = await BodyAsync(created);
        var id = body.GetProperty("user").GetProperty("id").GetInt32();
        var first = body.GetProperty("temporaryPassword").GetString().ShouldNotBeNull();
        using var reset = await owner.PostAsync($"{Users}/{Text(id)}/reset-password", null, Token);
        var second = (await BodyAsync(reset)).GetProperty("temporaryPassword").GetString()
            .ShouldNotBeNull();

        var records = new List<ActivityLog>();
        records.AddRange(await RecordsAsync(ActivityActions.UserCreated));
        records.AddRange(await RecordsAsync(ActivityActions.UserPasswordReset));

        records.Count.ShouldBe(2);
        var written = string.Concat(records.Select(record => record.OldValues + record.NewValues));
        written.ShouldContain("secretive");
        written.ShouldNotContain(first);
        written.ShouldNotContain(second);
    }

    [Fact]
    public async Task Direct_permissions_add_and_remove_and_replace_the_earlier_ones()
    {
        using var owner = await OwnerClientAsync();
        var cashier = await RoleIdAsync(SystemRoles.Cashier, PermissionScope.Desktop);
        var id = await CreateAsync(owner, "custom", roleIds: [cashier]);

        using var first = await SetPermissionsAsync(
            owner,
            id,
            ("Products.Create", "Allow"),
            ("Sales.Create", "Deny"));
        var changed = (await ReadAccessAsync(id)).ShouldNotBeNull();
        using var second = await SetPermissionsAsync(owner, id, ("Products.Create", "Deny"));
        var replaced = (await ReadAccessAsync(id)).ShouldNotBeNull();
        using var repeated = await SetPermissionsAsync(owner, id, ("Products.Create", "Deny"));

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(first)).GetProperty("permissions").GetArrayLength().ShouldBe(2);
        changed.Has("Products.Create").ShouldBeTrue();
        changed.Has("Sales.Create").ShouldBeFalse();
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        replaced.Has("Products.Create").ShouldBeFalse();
        replaced.Has("Sales.Create").ShouldBeTrue();
        repeated.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await RecordsAsync(ActivityActions.UserPermissionsChanged)).Count.ShouldBe(2);
    }

    [Theory]
    [InlineData("Users.Manage")]
    [InlineData("WebProducts.View")]
    [InlineData("Nothing.Here")]
    public async Task Permission_outside_the_staff_reach_is_refused(string code)
    {
        using var owner = await OwnerClientAsync();
        var id = await CreateAsync(owner, "limited");

        using var response = await SetPermissionsAsync(
            owner,
            id,
            ("Products.View", "Allow"),
            (code, "Allow"));

        await ShouldRefuseFieldAsync(response, "permissions");
        (await ReadAccessAsync(id)).ShouldNotBeNull().Permissions.ShouldBeEmpty();
    }

    [Fact]
    public async Task Same_permission_twice_is_refused()
    {
        using var owner = await OwnerClientAsync();
        var id = await CreateAsync(owner, "twice");

        using var response = await SetPermissionsAsync(
            owner,
            id,
            ("Products.View", "Allow"),
            ("Products.View", "Deny"));

        await ShouldRefuseFieldAsync(response, "permissions");
    }

    [Fact]
    public async Task Permission_list_holds_the_whole_catalog()
    {
        using var owner = await OwnerClientAsync();

        using var response = await owner.GetAsync("/api/v1/permissions", Token);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetArrayLength().ShouldBe(PermissionCatalog.All.Count);
    }

    [Fact]
    public async Task List_filters_by_name_type_and_state_in_pages()
    {
        using var owner = await OwnerClientAsync();
        await CreateAsync(owner, "karim.one");
        var second = await CreateAsync(owner, "karim.two");
        await CreateAsync(owner, "karim.web", "WebStaff");
        await CreateAsync(owner, "other");
        await DisableAsync(second);

        using var byName = await owner.GetAsync($"{Users}?search=karim&pageSize=2", Token);
        using var filtered = await owner.GetAsync(
            $"{Users}?search=karim&userType=DesktopStaff&isActive=true",
            Token);

        var page = await BodyAsync(byName);
        page.GetProperty("totalCount").GetInt32().ShouldBe(3);
        page.GetProperty("totalPages").GetInt32().ShouldBe(2);
        page.GetProperty("items").GetArrayLength().ShouldBe(2);
        (await BodyAsync(filtered)).GetProperty("items").EnumerateArray().ShouldHaveSingleItem()
            .GetProperty("userName").GetString().ShouldBe("karim.one");
    }

    [Fact]
    public async Task Page_size_above_the_limit_is_refused()
    {
        using var owner = await OwnerClientAsync();

        using var response = await owner.GetAsync($"{Users}?pageSize=101", Token);

        await ShouldRefuseFieldAsync(response, "pageSize");
    }

    [Fact]
    public async Task Unknown_user_is_not_found()
    {
        using var owner = await OwnerClientAsync();

        using var read = await owner.GetAsync($"{Users}/999999", Token);
        using var reset = await owner.PostAsync($"{Users}/999999/reset-password", null, Token);

        read.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        reset.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Only_the_owner_manages_staff()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = ClientOf(cashier);

        using var users = await client.GetAsync(Users, Token);
        using var permissions = await client.GetAsync("/api/v1/permissions", Token);
        using var create = await PostUserAsync(client, "intruder", "DesktopStaff");

        users.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        permissions.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        create.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static string Text(int value) => value.ToString(CultureInfo.InvariantCulture);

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

    private static Task<HttpResponseMessage> PostUserAsync(
        HttpClient client,
        string userName,
        string userType,
        string? email = null,
        int? branchId = null,
        int[]? roleIds = null) =>
        client.PostAsJsonAsync(
            Users,
            new { fullName = "Test Person", userName, userType, email, branchId, roleIds },
            Token);

    private static async Task<int> CreateAsync(
        HttpClient client,
        string userName,
        string userType = "DesktopStaff",
        string? email = null,
        int[]? roleIds = null)
    {
        using var response = await PostUserAsync(client, userName, userType, email, roleIds: roleIds);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);

        return (await BodyAsync(response)).GetProperty("user").GetProperty("id").GetInt32();
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, int id)
    {
        using var response = await client.GetAsync($"{Users}/{Text(id)}", Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);

        return await BodyAsync(response);
    }

    private static Task<HttpResponseMessage> SetPermissionsAsync(
        HttpClient client,
        int userId,
        params (string Code, string Effect)[] overrides) =>
        client.PutAsJsonAsync(
            $"{Users}/{Text(userId)}/permissions",
            new { permissions = overrides.Select(item => new { code = item.Code, effect = item.Effect }) },
            Token);

    private static Task<HttpResponseMessage> LoginAsync(
        HttpClient client,
        string userName,
        string password) =>
        client.PostAsJsonAsync(Login, new { userName, password }, Token);

    private static Task<HttpResponseMessage> RefreshAsync(HttpClient client, string refreshToken) =>
        client.PostAsJsonAsync(Refresh, new { refreshToken }, Token);

    private static async Task<(string AccessToken, string RefreshToken)> SignInAsync(
        HttpClient client,
        string userName,
        string password)
    {
        using var response = await LoginAsync(client, userName, password);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(response);

        return (
            body.GetProperty("accessToken").GetString().ShouldNotBeNull(),
            body.GetProperty("refreshToken").GetString().ShouldNotBeNull());
    }

    private async Task<User> ReadyAccountAsync()
    {
        await SeedAsync();

        return await ReadyOwnerAsync();
    }

    private async Task<HttpClient> OwnerClientAsync() => ClientOf(await ReadyAccountAsync());

    private HttpClient ClientOf(User user)
    {
        var token = StaffTestSession.Issue(Factory.Services, user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }

    // A staff member who can sign in with a known password.
    private async Task<User> AddPersonAsync()
    {
        var staff = await AddStaffAsync(UserType.DesktopStaff);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await context.Users.SingleAsync(item => item.Id == staff.Id, Token);
        user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(_password);
        await context.SaveChangesAsync(Token);

        return user;
    }

    private async Task<User> ReadUserAsync(int id)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Users.SingleAsync(user => user.Id == id, Token);
    }

    private async Task<int> CountUsersAsync(UserType userType)
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Users.CountAsync(user => user.UserType == userType, Token);
    }

    private async Task<int> RoleIdAsync(string name, PermissionScope scope)
    {
        await using var services = CreateScope();
        var role = await services.ServiceProvider.GetRequiredService<AppDbContext>()
            .Roles.SingleAsync(item => item.Name == name && item.Scope == scope, Token);

        return role.Id;
    }

    private async Task<int> MainBranchIdAsync()
    {
        await using var scope = CreateScope();
        var branch = await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Branches.SingleAsync(item => item.IsMain, Token);

        return branch.Id;
    }

    private async Task<int> AddBranchAsync(string name, bool isActive)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = name, IsActive = isActive };
        context.Branches.Add(branch);
        await context.SaveChangesAsync(Token);

        return branch.Id;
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

    private sealed class SomeoneElse : ICurrentUser
    {
        public SomeoneElse(int userId)
        {
            UserId = userId;
        }

        public bool IsAuthenticated => true;

        public int? UserId { get; }

        public int? BranchId => null;

        public bool HasAllBranchAccess => true;
    }
}
