using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class AuthEndpointsTests : AccessTest
{
    private const string Login = "/api/v1/auth/login";
    private const string Refresh = "/api/v1/auth/refresh";
    private const string Logout = "/api/v1/auth/logout";
    private const string ChangePassword = "/api/v1/auth/change-password";
    private const string Me = "/api/v1/auth/me";
    private const string CookieName = "elmahata_refresh";

    // Generated, so no password is stored in the repository.
    private readonly string _password = $"Aa1-{Guid.NewGuid():N}";
    private readonly string _newPassword = $"Bb2-{Guid.NewGuid():N}";
    private readonly string _wrongPassword = $"Cc3-{Guid.NewGuid():N}";

    public AuthEndpointsTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Desktop_login_returns_both_tokens_in_the_body()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();

        using var response = await LoginAsync(client, user, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
        response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        var body = await BodyAsync(response);
        Text(body, "accessToken").ShouldNotBeNullOrWhiteSpace();
        Text(body, "refreshToken").ShouldNotBeNullOrWhiteSpace();
        Text(body.GetProperty("user"), "userType").ShouldBe("DesktopStaff");
    }

    [Fact]
    public async Task Web_login_keeps_the_refresh_token_in_a_protected_cookie()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();

        using var response = await LoginAsync(client, user, _password, web: true);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(response)).GetProperty("refreshToken").ValueKind.ShouldBe(JsonValueKind.Null);
        var cookie = SetCookie(response).ToLowerInvariant();
        cookie.ShouldContain("httponly");
        cookie.ShouldContain("secure");
        cookie.ShouldContain("samesite=strict");
        cookie.ShouldContain("path=/api/v1/auth");
        CookieValue(response).ShouldNotBeEmpty();
    }

    [Fact]
    public async Task Wrong_password_returns_401_with_its_code()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();

        using var response = await LoginAsync(client, user, _wrongPassword);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        Text(await BodyAsync(response), "code").ShouldBe("invalid_credentials");
    }

    [Fact]
    public async Task Locked_account_returns_423()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();

        for (var attempt = 0; attempt < LockoutPolicy.MaxFailedAttempts; attempt++)
        {
            using var failed = await LoginAsync(client, user, _wrongPassword);
        }

        using var response = await LoginAsync(client, user, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.Locked);
        Text(await BodyAsync(response), "code").ShouldBe("account_locked");
    }

    [Fact]
    public async Task Disabled_account_returns_403()
    {
        var user = await AddCashierAsync();
        await DisableAsync(user.Id);
        using var client = CreateClient();

        using var response = await LoginAsync(client, user, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        Text(await BodyAsync(response), "code").ShouldBe("account_disabled");
    }

    [Fact]
    public async Task Missing_fields_return_400()
    {
        using var client = CreateClient();

        using var response = await PostAsync(client, Login, new { userName = "someone" });

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Desktop_refresh_replaces_the_token()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var first = await RefreshTokenOfNewSessionAsync(client, user);

        using var refreshed = await PostAsync(client, Refresh, new { refreshToken = first });
        using var reused = await PostAsync(client, Refresh, new { refreshToken = first });

        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
        Text(await BodyAsync(refreshed), "refreshToken").ShouldNotBe(first);
        reused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Reassigned_cashier_cannot_use_previous_branch_tokens_and_refresh_uses_current_branch()
    {
        var user = await AddCashierAsync();
        int originalBranch;
        int cashierRole;
        await using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            originalBranch = await db.Branches.Where(row => row.IsMain).Select(row => row.Id).SingleAsync(Token);
            cashierRole = await db.UserRoles.Where(row => row.UserId == user.Id).Select(row => row.RoleId).SingleAsync(Token);
            var stored = await db.Users.SingleAsync(row => row.Id == user.Id, Token);
            stored.BranchId = originalBranch;
            await db.SaveChangesAsync(Token);
        }

        using var admin = CreateClient();
        var ownerToken = StaffTestSession.Issue(Factory.Services, await ReadyOwnerAsync()).Value;
        using var branch = await PostAsync(admin, "/api/v1/branches", new { name = "Reassignment branch" }, accessToken: ownerToken);
        branch.StatusCode.ShouldBe(HttpStatusCode.Created);
        var newBranch = (await BodyAsync(branch)).GetProperty("id").GetInt32();
        const string terminals = "/api/v1/terminals";
        var previousMachine = Guid.NewGuid().ToString("N");
        using var oldTerminal = await PostAsync(admin, terminals, new { name = "Previous counter", machineKey = previousMachine, branchId = originalBranch }, accessToken: ownerToken);
        oldTerminal.StatusCode.ShouldBe(HttpStatusCode.Created);
        var oldId = (await BodyAsync(oldTerminal)).GetProperty("id").GetInt32();
        using var newTerminal = await PostAsync(admin, terminals, new { name = "New counter", machineKey = Guid.NewGuid().ToString("N"), branchId = newBranch }, accessToken: ownerToken);
        newTerminal.StatusCode.ShouldBe(HttpStatusCode.Created);
        var newId = (await BodyAsync(newTerminal)).GetProperty("id").GetInt32();

        using var client = CreateClient();
        using var firstLogin = await LoginAsync(client, user, _password);
        firstLogin.StatusCode.ShouldBe(HttpStatusCode.OK);
        var first = await BodyAsync(firstLogin);
        var access = Text(first, "accessToken");
        var refresh = Text(first, "refreshToken");
        var secondAccess = await AccessTokenOfNewSessionAsync(client, user);
        using var previous = await GetAsync(client, terminals, access);
        previous.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(previous)).EnumerateArray().Select(row => row.GetProperty("id").GetInt32()).ShouldBe(new[] { oldId });

        using var transfer = new HttpRequestMessage(HttpMethod.Put, $"/api/v1/users/{user.Id}");
        Authorize(transfer, ownerToken);
        transfer.Content = JsonContent.Create(new { fullName = user.FullName, branchId = newBranch, roleIds = new[] { cashierRole } });
        using var moved = await admin.SendAsync(transfer, Token);
        moved.StatusCode.ShouldBe(HttpStatusCode.OK);

        foreach (var stale in new[] { access, secondAccess })
        {
            using var read = await GetAsync(client, terminals, stale);
            read.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            using var open = await PostAsync(client, "/api/v1/shifts/open", new { machineKey = previousMachine, openingCash = 100m }, accessToken: stale);
            open.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        }

        using var renewed = await PostAsync(client, Refresh, new { refreshToken = refresh });
        renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var current = Text(await BodyAsync(renewed), "accessToken");
        using var visible = await GetAsync(client, terminals, current);
        visible.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(visible)).EnumerateArray().Select(row => row.GetProperty("id").GetInt32()).ShouldBe(new[] { newId });
        using var denied = await PostAsync(client, "/api/v1/shifts/open", new { machineKey = previousMachine, openingCash = 100m }, accessToken: current);
        denied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var oldRead = await GetAsync(client, terminals, access);
        oldRead.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        await using var check = CreateScope();
        (await check.ServiceProvider.GetRequiredService<AppDbContext>().Shifts.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
    }

    [Fact]
    public async Task Web_refresh_works_with_the_cookie_and_no_body()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var cookie = await CookieOfNewSessionAsync(client, user);

        using var response = await PostAsync(client, Refresh, body: null, web: true, cookie: cookie);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        CookieValue(response).ShouldNotBe(cookie);
        (await BodyAsync(response)).GetProperty("refreshToken").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Cross_origin_web_refresh_does_not_consume_the_valid_cookie()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var cookie = await CookieOfNewSessionAsync(client, user);
        client.DefaultRequestHeaders.Add("Origin", "https://untrusted.example.test");
        using var rejected = await PostAsync(client, Refresh, body: null, web: true, cookie: cookie);
        rejected.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        rejected.Headers.Contains("Set-Cookie").ShouldBeFalse();
        client.DefaultRequestHeaders.Remove("Origin");
        using var genuine = await PostAsync(client, Refresh, body: null, web: true, cookie: cookie);
        genuine.StatusCode.ShouldBe(HttpStatusCode.OK);
        CookieValue(genuine).ShouldNotBe(cookie);
    }

    [Fact]
    public async Task Cookie_is_ignored_without_the_client_type_header()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var cookie = await CookieOfNewSessionAsync(client, user);

        using var forged = await PostAsync(client, Refresh, body: null, cookie: cookie);
        using var genuine = await PostAsync(client, Refresh, body: null, web: true, cookie: cookie);

        forged.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        genuine.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Failed_web_refresh_removes_the_cookie()
    {
        using var client = CreateClient();

        using var response = await PostAsync(client, Refresh, body: null, web: true, cookie: "unknown");

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        CookieValue(response).ShouldBeEmpty();
    }

    [Fact]
    public async Task Desktop_logout_ends_the_session()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var token = await RefreshTokenOfNewSessionAsync(client, user);

        using var logout = await PostAsync(client, Logout, new { refreshToken = token });
        using var refresh = await PostAsync(client, Refresh, new { refreshToken = token });

        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Web_logout_ends_the_session_and_removes_the_cookie()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var cookie = await CookieOfNewSessionAsync(client, user);

        using var logout = await PostAsync(client, Logout, body: null, web: true, cookie: cookie);
        using var refresh = await PostAsync(client, Refresh, body: null, web: true, cookie: cookie);

        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        CookieValue(logout).ShouldBeEmpty();
        refresh.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Me_returns_the_user_and_their_permissions()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var accessToken = await AccessTokenOfNewSessionAsync(client, user);

        using var response = await GetAsync(client, Me, accessToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(response);
        Text(body.GetProperty("user"), "userName").ShouldBe(user.UserName);
        var permissions = body.GetProperty("permissions").EnumerateArray().Select(item => item.GetString()).ToList();
        permissions.ShouldContain("Sales.Create");
        permissions.ShouldNotContain("Users.Manage");
    }

    [Fact]
    public async Task Me_requires_a_signed_in_user()
    {
        using var client = CreateClient();

        using var response = await GetAsync(client, Me, accessToken: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Temporary_password_must_be_changed_before_anything_else()
    {
        var user = await AddCashierAsync(mustChangePassword: true);
        using var client = CreateClient();
        var temporary = await AccessTokenOfNewSessionAsync(client, user);

        using var me = await GetAsync(client, Me, temporary);
        using var blocked = await GetAsync(client, "/test/sell", temporary);
        using var changed = await PostAsync(
            client,
            ChangePassword,
            new { currentPassword = _password, newPassword = _newPassword },
            accessToken: temporary);
        var renewed = Text(await BodyAsync(changed), "accessToken");
        using var allowed = await GetAsync(client, "/test/sell", renewed);

        me.StatusCode.ShouldBe(HttpStatusCode.OK);
        blocked.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Weak_new_password_names_the_field()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var accessToken = await AccessTokenOfNewSessionAsync(client, user);

        using var response = await PostAsync(
            client,
            ChangePassword,
            new { currentPassword = _password, newPassword = "short" },
            accessToken: accessToken);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var body = await BodyAsync(response);
        body.GetProperty("errors").GetProperty("newPassword").GetArrayLength().ShouldBeGreaterThan(0);
    }

    [Fact]
    public async Task Web_password_change_sends_a_new_cookie()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var accessToken = await AccessTokenOfNewSessionAsync(client, user);

        using var response = await PostAsync(
            client,
            ChangePassword,
            new { currentPassword = _password, newPassword = _newPassword },
            web: true,
            accessToken: accessToken);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        CookieValue(response).ShouldNotBeEmpty();
        (await BodyAsync(response)).GetProperty("refreshToken").ValueKind.ShouldBe(JsonValueKind.Null);
    }

    [Fact]
    public async Task Logout_revokes_access_immediately_but_keeps_another_device()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        using var firstLogin = await LoginAsync(client, user, _password);
        using var secondLogin = await LoginAsync(client, user, _password);
        var first = await BodyAsync(firstLogin);
        var second = await BodyAsync(secondLogin);
        var access = Text(first, "accessToken");
        using var before = await GetAsync(client, Me, access);
        before.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var logout = await PostAsync(client, Logout, new { refreshToken = Text(first, "refreshToken") });
        logout.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var revoked = await GetAsync(client, Me, access);
        using var other = await GetAsync(client, Me, Text(second, "accessToken"));
        revoked.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Rotation_revokes_old_access_and_reuse_revokes_every_device()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        using var firstLogin = await LoginAsync(client, user, _password);
        using var secondLogin = await LoginAsync(client, user, _password);
        var first = await BodyAsync(firstLogin);
        var second = await BodyAsync(secondLogin);
        var refreshToken = Text(first, "refreshToken");
        using var rotated = await PostAsync(client, Refresh, new { refreshToken });
        rotated.StatusCode.ShouldBe(HttpStatusCode.OK);
        var replacement = await BodyAsync(rotated);
        using var oldAccess = await GetAsync(client, Me, Text(first, "accessToken"));
        using var newAccess = await GetAsync(client, Me, Text(replacement, "accessToken"));
        oldAccess.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        newAccess.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var reused = await PostAsync(client, Refresh, new { refreshToken });
        reused.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var revokedReplacement = await GetAsync(client, Me, Text(replacement, "accessToken"));
        using var revokedOther = await GetAsync(client, Me, Text(second, "accessToken"));
        revokedReplacement.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        revokedOther.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Changing_password_revokes_old_access_on_every_device()
    {
        var user = await AddCashierAsync();
        using var client = CreateClient();
        var first = await AccessTokenOfNewSessionAsync(client, user);
        var second = await AccessTokenOfNewSessionAsync(client, user);
        using var changed = await PostAsync(client, ChangePassword,
            new { currentPassword = _password, newPassword = _newPassword }, accessToken: first);
        changed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var oldFirst = await GetAsync(client, Me, first);
        using var oldSecond = await GetAsync(client, Me, second);
        using var renewed = await GetAsync(client, Me, Text(await BodyAsync(changed), "accessToken"));
        oldFirst.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        oldSecond.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        renewed.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client,
        string path,
        object? body,
        bool web = false,
        string? cookie = null,
        string? accessToken = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(path, UriKind.Relative));

        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        if (web)
        {
            request.Headers.Add("X-Client-Type", "web");
        }

        if (cookie is not null)
        {
            request.Headers.Add("Cookie", $"{CookieName}={cookie}");
        }

        Authorize(request, accessToken);

        return await client.SendAsync(request, Token);
    }

    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? accessToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(path, UriKind.Relative));
        Authorize(request, accessToken);

        return await client.SendAsync(request, Token);
    }

    private static void Authorize(HttpRequestMessage request, string? accessToken)
    {
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }
    }

    private static Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>(Token);

    private static string Text(JsonElement element, string property) =>
        element.GetProperty(property).GetString().ShouldNotBeNull();

    private static string SetCookie(HttpResponseMessage response) =>
        response.Headers.GetValues("Set-Cookie").ShouldHaveSingleItem();

    private static string CookieValue(HttpResponseMessage response) =>
        SetCookie(response).Split(';')[0][(CookieName.Length + 1)..];

    // Cookies are handled by hand, so each test states exactly what is sent.
    private HttpClient CreateClient() =>
        Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });

    private Task<HttpResponseMessage> LoginAsync(HttpClient client, User user, string password, bool web = false) =>
        PostAsync(client, Login, new { userName = user.UserName, password }, web);

    private async Task<string> RefreshTokenOfNewSessionAsync(HttpClient client, User user)
    {
        using var response = await LoginAsync(client, user, _password);

        return Text(await BodyAsync(response), "refreshToken");
    }

    private async Task<string> AccessTokenOfNewSessionAsync(HttpClient client, User user)
    {
        using var response = await LoginAsync(client, user, _password);

        return Text(await BodyAsync(response), "accessToken");
    }

    private async Task<string> CookieOfNewSessionAsync(HttpClient client, User user)
    {
        using var response = await LoginAsync(client, user, _password, web: true);

        return CookieValue(response);
    }

    private async Task<User> AddCashierAsync(bool mustChangePassword = false)
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(
            UserType.DesktopStaff,
            isCashier: true,
            mustChangePassword: mustChangePassword);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var user = await context.Users.SingleAsync(item => item.Id == cashier.Id, Token);
        user.PasswordHash = hasher.Hash(_password);
        await context.SaveChangesAsync(Token);

        return user;
    }
}
