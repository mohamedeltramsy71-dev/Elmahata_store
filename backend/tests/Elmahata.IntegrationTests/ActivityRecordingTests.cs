using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Domain.Activity;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Which sign in operations leave a record.</summary>
[Collection(DatabaseTestGroup.Name)]
public class ActivityRecordingTests : AccessTest
{
    private const string Login = "/api/v1/auth/login";
    private const string Refresh = "/api/v1/auth/refresh";
    private const string Logout = "/api/v1/auth/logout";
    private const string ChangePassword = "/api/v1/auth/change-password";

    // Generated, so no password is stored in the repository.
    private readonly string _password = $"Aa1-{Guid.NewGuid():N}";
    private readonly string _newPassword = $"Bb2-{Guid.NewGuid():N}";
    private readonly string _wrongPassword = $"Cc3-{Guid.NewGuid():N}";

    public ActivityRecordingTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Successful_sign_in_is_recorded()
    {
        var user = await AddPersonAsync();
        using var client = Factory.CreateClient();

        using var response = await LoginAsync(client, user, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var record = (await ReadRecordsAsync()).ShouldHaveSingleItem();
        record.Action.ShouldBe(ActivityActions.UserSignedIn);
        record.EntityType.ShouldBe(ActivityEntityTypes.User);
        record.EntityId.ShouldBe(Text(user.Id));
        record.UserId.ShouldBe(user.Id);
        record.BranchId.ShouldBe(user.BranchId);
        record.OldValues.ShouldBeNull();
        record.NewValues.ShouldBeNull();
    }

    [Fact]
    public async Task Single_wrong_password_and_unknown_user_are_not_recorded()
    {
        var user = await AddPersonAsync();
        using var client = Factory.CreateClient();

        using var wrong = await LoginAsync(client, user, _wrongPassword);
        using var unknown = await client.PostAsJsonAsync(
            Login,
            new { userName = "nobody", password = _password },
            Token);

        wrong.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        unknown.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await ReadRecordsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Disabled_account_is_not_recorded_as_signed_in()
    {
        var user = await AddPersonAsync();
        await DisableAsync(user.Id);
        using var client = Factory.CreateClient();

        using var response = await LoginAsync(client, user, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await ReadRecordsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Lock_is_recorded_once_as_done_by_the_system()
    {
        var user = await AddPersonAsync();
        using var client = Factory.CreateClient();

        for (var attempt = 0; attempt <= LockoutPolicy.MaxFailedAttempts; attempt++)
        {
            using var failed = await LoginAsync(client, user, _wrongPassword);
        }

        var record = (await ReadRecordsAsync()).ShouldHaveSingleItem();
        record.Action.ShouldBe(ActivityActions.UserLockedOut);
        record.EntityId.ShouldBe(Text(user.Id));
        record.UserId.ShouldBeNull();
    }

    [Fact]
    public async Task Password_change_is_recorded()
    {
        var user = await AddPersonAsync();
        using var client = SignedInClient(user);

        using var response = await ChangeAsync(client, _password);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var record = (await ReadRecordsAsync()).ShouldHaveSingleItem();
        record.Action.ShouldBe(ActivityActions.UserPasswordChanged);
        record.UserId.ShouldBe(user.Id);
        record.OldValues.ShouldBeNull();
        record.NewValues.ShouldBeNull();
    }

    [Fact]
    public async Task Lock_by_a_wrong_current_password_is_recorded()
    {
        var user = await AddPersonAsync();
        using var client = SignedInClient(user);

        for (var attempt = 0; attempt < LockoutPolicy.MaxFailedAttempts; attempt++)
        {
            using var failed = await ChangeAsync(client, _wrongPassword);
        }

        var record = (await ReadRecordsAsync()).ShouldHaveSingleItem();
        record.Action.ShouldBe(ActivityActions.UserLockedOut);
        record.UserId.ShouldBeNull();
    }

    [Fact]
    public async Task Refresh_and_logout_are_not_recorded()
    {
        var user = await AddPersonAsync();
        using var client = Factory.CreateClient();
        using var login = await LoginAsync(client, user, _password);
        var first = await RefreshTokenAsync(login);

        using var refreshed = await client.PostAsJsonAsync(Refresh, new { refreshToken = first }, Token);
        var second = await RefreshTokenAsync(refreshed);
        using var logout = await client.PostAsJsonAsync(Logout, new { refreshToken = second }, Token);

        logout.IsSuccessStatusCode.ShouldBeTrue();
        (await ReadRecordsAsync()).Count.ShouldBe(1);
    }

    private static string Text(int id) => id.ToString(CultureInfo.InvariantCulture);

    private static async Task<string> RefreshTokenAsync(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>(Token);

        return body.GetProperty("refreshToken").GetString().ShouldNotBeNull();
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, User user, string password) =>
        client.PostAsJsonAsync(Login, new { userName = user.UserName, password }, Token);

    private Task<HttpResponseMessage> ChangeAsync(HttpClient client, string currentPassword) =>
        client.PostAsJsonAsync(
            ChangePassword,
            new { currentPassword, newPassword = _newPassword },
            Token);

    private HttpClient SignedInClient(User user)
    {
        var token = Factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(user);
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }

    private async Task<User> AddPersonAsync()
    {
        var added = await AddStaffAsync(UserType.DesktopStaff);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await context.Users.SingleAsync(item => item.Id == added.Id, Token);
        user.PasswordHash = scope.ServiceProvider.GetRequiredService<IPasswordHasher>().Hash(_password);
        await context.SaveChangesAsync(Token);

        return user;
    }

    // The test has no branch of its own, so the branch filter is left out.
    private async Task<List<ActivityLog>> ReadRecordsAsync()
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .ActivityLogs.IgnoreQueryFilters().ToListAsync(Token);
    }
}
