using Elmahata.Application.Abstractions;
using Elmahata.Application.Authentication;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class AuthServiceTests : DatabaseTest
{
    private const string UserName = "cashier";

    // Generated, so no password is stored in the repository.
    private readonly string _password = $"Aa1-{Guid.NewGuid():N}";
    private readonly string _newPassword = $"Bb2-{Guid.NewGuid():N}";
    private readonly string _wrongPassword = $"Cc3-{Guid.NewGuid():N}";

    public AuthServiceTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Login_with_a_temporary_password_asks_to_change_it()
    {
        var userId = await AddUserAsync();

        var result = await LoginAsync("  CASHIER ", _password);

        result.IsSuccess.ShouldBeTrue();
        result.Value.User.Id.ShouldBe(userId);
        result.Value.User.MustChangePassword.ShouldBeTrue();
        result.Value.AccessToken.ShouldNotBeNullOrWhiteSpace();
        result.Value.RefreshTokenExpiresAtUtc.ShouldBe(
            Factory.Clock.UtcNow.AddDays(14),
            TimeSpan.FromMinutes(1));
    }

    [Fact]
    public async Task Only_the_hash_of_the_refresh_token_is_stored()
    {
        await AddUserAsync();

        var tokens = (await LoginAsync(UserName, _password)).Value;

        var session = (await SessionsAsync()).ShouldHaveSingleItem();
        session.TokenHash.ShouldNotBe(tokens.RefreshToken);
        session.DeviceName.ShouldBe("Test device");
        session.CreatedByIp.ShouldBe("127.0.0.1");
    }

    [Fact]
    public async Task Unknown_user_and_wrong_password_get_the_same_error()
    {
        await AddUserAsync();

        var unknown = await LoginAsync("nobody", _password);
        var wrong = await LoginAsync(UserName, _wrongPassword);

        unknown.Error.ShouldBe(AuthErrors.InvalidCredentials);
        wrong.Error.ShouldBe(AuthErrors.InvalidCredentials);
    }

    [Fact]
    public async Task Five_failures_lock_the_account_even_for_the_right_password()
    {
        await AddUserAsync();

        for (var attempt = 0; attempt < LockoutPolicy.MaxFailedAttempts; attempt++)
        {
            (await LoginAsync(UserName, _wrongPassword)).Error.ShouldBe(AuthErrors.InvalidCredentials);
        }

        (await LoginAsync(UserName, _password)).Error.ShouldBe(AuthErrors.AccountLocked);
    }

    [Fact]
    public async Task Lock_ends_after_its_duration()
    {
        await AddUserAsync();

        for (var attempt = 0; attempt < LockoutPolicy.MaxFailedAttempts; attempt++)
        {
            await LoginAsync(UserName, _wrongPassword);
        }

        Factory.Clock.Advance(LockoutPolicy.Duration + TimeSpan.FromSeconds(1));

        (await LoginAsync(UserName, _password)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Parallel_failures_are_all_counted()
    {
        await AddUserAsync();

        var results = await Task.WhenAll(
            Enumerable.Range(0, 10).Select(_ => Task.Run(() => LoginAsync(UserName, _wrongPassword), Token)));

        results.Count(result => result.Error == AuthErrors.InvalidCredentials)
            .ShouldBe(LockoutPolicy.MaxFailedAttempts);
        results.Count(result => result.Error == AuthErrors.AccountLocked)
            .ShouldBe(10 - LockoutPolicy.MaxFailedAttempts);
    }

    [Fact]
    public async Task Disabled_account_is_reported_only_with_the_right_password()
    {
        await AddUserAsync(isActive: false);

        (await LoginAsync(UserName, _wrongPassword)).Error.ShouldBe(AuthErrors.InvalidCredentials);
        (await LoginAsync(UserName, _password)).Error.ShouldBe(AuthErrors.AccountDisabled);
        (await SessionsAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task Refresh_replaces_the_token_and_starts_its_lifetime_again()
    {
        await AddUserAsync();
        var first = (await LoginAsync(UserName, _password)).Value;
        Factory.Clock.Advance(TimeSpan.FromDays(10));

        var second = await RefreshAsync(first.RefreshToken);

        second.IsSuccess.ShouldBeTrue();
        second.Value.RefreshToken.ShouldNotBe(first.RefreshToken);
        second.Value.RefreshTokenExpiresAtUtc.ShouldBeGreaterThan(first.RefreshTokenExpiresAtUtc.AddDays(9));
        var sessions = await SessionsAsync();
        sessions.Count.ShouldBe(2);
        sessions[0].RevokedAtUtc.ShouldNotBeNull();
        sessions[0].ReplacedByTokenId.ShouldBe(sessions[1].Id);
        sessions[1].RevokedAtUtc.ShouldBeNull();
        sessions[1].DeviceName.ShouldBe("Test device");
    }

    [Fact]
    public async Task Reusing_a_replaced_token_ends_every_session()
    {
        await AddUserAsync();
        var stolen = (await LoginAsync(UserName, _password)).Value;
        var otherDevice = (await LoginAsync(UserName, _password)).Value;
        var replacement = (await RefreshAsync(stolen.RefreshToken)).Value;

        var reused = await RefreshAsync(stolen.RefreshToken);

        reused.Error.ShouldBe(AuthErrors.InvalidRefreshToken);
        (await RefreshAsync(replacement.RefreshToken)).IsFailure.ShouldBeTrue();
        (await RefreshAsync(otherDevice.RefreshToken)).IsFailure.ShouldBeTrue();
        (await SessionsAsync()).ShouldAllBe(session => session.RevokedAtUtc != null);
    }

    [Fact]
    public async Task One_token_refreshed_in_parallel_works_only_once()
    {
        await AddUserAsync();
        var tokens = (await LoginAsync(UserName, _password)).Value;

        var results = await Task.WhenAll(
            Enumerable.Range(0, 5).Select(_ => Task.Run(() => RefreshAsync(tokens.RefreshToken), Token)));

        results.Count(result => result.IsSuccess).ShouldBe(1);
        (await SessionsAsync()).ShouldAllBe(session => session.RevokedAtUtc != null);
    }

    [Fact]
    public async Task Expired_token_is_refused()
    {
        await AddUserAsync();
        var tokens = (await LoginAsync(UserName, _password)).Value;
        Factory.Clock.Advance(TimeSpan.FromDays(14));

        (await RefreshAsync(tokens.RefreshToken)).Error.ShouldBe(AuthErrors.InvalidRefreshToken);
    }

    [Fact]
    public async Task Disabled_user_cannot_refresh()
    {
        var userId = await AddUserAsync();
        var tokens = (await LoginAsync(UserName, _password)).Value;
        await DisableAsync(userId);

        var result = await RefreshAsync(tokens.RefreshToken);

        result.Error.ShouldBe(AuthErrors.InvalidRefreshToken);
        (await SessionsAsync()).ShouldAllBe(session => session.RevokedAtUtc != null);
    }

    [Fact]
    public async Task Logout_ends_only_that_session()
    {
        await AddUserAsync();
        var leaving = (await LoginAsync(UserName, _password)).Value;
        var staying = (await LoginAsync(UserName, _password)).Value;

        (await LogoutAsync(leaving.RefreshToken)).IsSuccess.ShouldBeTrue();

        (await RefreshAsync(leaving.RefreshToken)).IsFailure.ShouldBeTrue();
        (await RefreshAsync(staying.RefreshToken)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Changing_the_password_replaces_every_session()
    {
        var userId = await AddUserAsync();
        var first = (await LoginAsync(UserName, _password)).Value;
        var second = (await LoginAsync(UserName, _password)).Value;
        SignInAs(userId);

        var changed = await ChangePasswordAsync(_password, _newPassword);

        changed.IsSuccess.ShouldBeTrue();
        changed.Value.User.MustChangePassword.ShouldBeFalse();
        (await SessionsAsync()).Count(session => session.RevokedAtUtc == null).ShouldBe(1);
        (await RefreshAsync(changed.Value.RefreshToken)).IsSuccess.ShouldBeTrue();
        (await RefreshAsync(first.RefreshToken)).IsFailure.ShouldBeTrue();
        (await RefreshAsync(second.RefreshToken)).IsFailure.ShouldBeTrue();
        (await LoginAsync(UserName, _password)).Error.ShouldBe(AuthErrors.InvalidCredentials);
        (await LoginAsync(UserName, _newPassword)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task Wrong_current_password_counts_toward_the_lock()
    {
        var userId = await AddUserAsync();
        SignInAs(userId);

        for (var attempt = 0; attempt < LockoutPolicy.MaxFailedAttempts; attempt++)
        {
            (await ChangePasswordAsync(_wrongPassword, _newPassword))
                .Error.ShouldBe(AuthErrors.WrongCurrentPassword);
        }

        (await ChangePasswordAsync(_password, _newPassword)).Error.ShouldBe(AuthErrors.AccountLocked);
        (await LoginAsync(UserName, _password)).Error.ShouldBe(AuthErrors.AccountLocked);
    }

    [Fact]
    public async Task Weak_new_password_is_refused()
    {
        var userId = await AddUserAsync();
        SignInAs(userId);

        var result = await ChangePasswordAsync(_password, "short");

        var fields = result.Error.ShouldNotBeNull().FieldErrors.ShouldNotBeNull();
        fields["newPassword"].ShouldContain(nameof(PasswordViolation.TooShort));
        (await LoginAsync(UserName, _password)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task New_password_must_differ_from_the_current_one()
    {
        var userId = await AddUserAsync();
        SignInAs(userId);

        var result = await ChangePasswordAsync(_password, _password);

        result.Error.ShouldBe(AuthErrors.PasswordUnchanged);
    }

    [Fact]
    public async Task Anonymous_caller_cannot_change_a_password()
    {
        await AddUserAsync();

        var result = await ChangePasswordAsync(_password, _newPassword);

        result.Error.ShouldBe(AuthErrors.NotSignedIn);
    }

    private async Task<int> AddUserAsync(bool isActive = true)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var user = new User
        {
            FullName = "Test Cashier",
            UserName = UserName,
            PasswordHash = hasher.Hash(_password),
            UserType = UserType.DesktopStaff,
            MustChangePassword = true,
            IsActive = isActive,
        };
        context.Users.Add(user);
        await context.SaveChangesAsync(Token);

        return user.Id;
    }

    private async Task DisableAsync(int userId)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await context.Users.SingleAsync(item => item.Id == userId, Token);
        user.IsActive = false;
        await context.SaveChangesAsync(Token);
    }

    private async Task<List<RefreshToken>> SessionsAsync()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        return await context.RefreshTokens.OrderBy(session => session.Id).ToListAsync(Token);
    }

    private void SignInAs(int userId)
    {
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = userId;
    }

    // Every call gets its own scope, as every request does.
    private async Task<T> UseServiceAsync<T>(Func<AuthService, Task<T>> action)
    {
        await using var scope = CreateScope();

        return await action(scope.ServiceProvider.GetRequiredService<AuthService>());
    }

    private Task<Result<AuthTokens>> LoginAsync(string userName, string password) =>
        UseServiceAsync(service => service.LoginAsync(
            userName,
            password,
            new ClientInfo("127.0.0.1", "Test device"),
            Token));

    private Task<Result<AuthTokens>> RefreshAsync(string refreshToken) =>
        UseServiceAsync(service => service.RefreshAsync(refreshToken, new ClientInfo(), Token));

    private Task<Result> LogoutAsync(string refreshToken) =>
        UseServiceAsync(service => service.LogoutAsync(refreshToken, Token));

    private Task<Result<AuthTokens>> ChangePasswordAsync(string currentPassword, string newPassword) =>
        UseServiceAsync(service => service.ChangePasswordAsync(
            currentPassword,
            newPassword,
            new ClientInfo(),
            Token));
}
