using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Authentication;

/// <summary>
/// Sign in sessions of staff users. Every change to an account runs in a transaction
/// that locks the user first, so parallel requests cannot slip past a rule.
/// </summary>
public sealed class AuthService
{
    private const int MaxIpAddressLength = 45;
    private const int MaxDeviceNameLength = 100;
    private const string NewPasswordField = "newPassword";

    private readonly IAppDbContext _context;
    private readonly IUserLock _userLock;
    private readonly IPasswordHasher _passwordHasher;
    private readonly UnknownUserPasswordHash _unknownUserPassword;
    private readonly ITokenService _tokenService;
    private readonly IRefreshTokenGenerator _refreshTokens;
    private readonly SessionSettings _settings;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IActivityLogger _activity;

    public AuthService(
        IAppDbContext context,
        IUserLock userLock,
        IPasswordHasher passwordHasher,
        UnknownUserPasswordHash unknownUserPassword,
        ITokenService tokenService,
        IRefreshTokenGenerator refreshTokens,
        SessionSettings settings,
        IClock clock,
        ICurrentUser currentUser,
        IActivityLogger activity)
    {
        _context = context;
        _userLock = userLock;
        _passwordHasher = passwordHasher;
        _unknownUserPassword = unknownUserPassword;
        _tokenService = tokenService;
        _refreshTokens = refreshTokens;
        _settings = settings;
        _clock = clock;
        _currentUser = currentUser;
        _activity = activity;
    }

    public async Task<Result<AuthTokens>> LoginAsync(
        string userName,
        string password,
        ClientInfo client,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(userName);
        ArgumentNullException.ThrowIfNull(password);
        ArgumentNullException.ThrowIfNull(client);

        var normalized = User.NormalizeUserName(userName);
        var userId = await _context.Users
            .Where(user => user.UserName == normalized)
            .Select(user => (int?)user.Id)
            .SingleOrDefaultAsync(cancellationToken);

        if (userId is null)
        {
            _unknownUserPassword.Verify(password);

            return Result<AuthTokens>.Failure(AuthErrors.InvalidCredentials);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var user = await LockUserAsync(userId.Value, cancellationToken);
        var now = _clock.UtcNow;

        if (user.IsLockedOut(now))
        {
            return Result<AuthTokens>.Failure(AuthErrors.AccountLocked);
        }

        if (!PasswordMatches(user, password))
        {
            RegisterFailedAttempt(user, now);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result<AuthTokens>.Failure(AuthErrors.InvalidCredentials);
        }

        // Checked after the password, so only its owner learns that the account is disabled.
        if (!user.IsActive)
        {
            return Result<AuthTokens>.Failure(AuthErrors.AccountDisabled);
        }

        user.RegisterSuccessfulLogin(now);
        var (session, refreshToken) = StartSession(user, client, now);
        Record(ActivityActions.UserSignedIn, user, ActivityActor.Of(user));
        await _context.SaveChangesAsync(cancellationToken);
        var tokens = CreateSessionTokens(user, session, refreshToken);
        await transaction.CommitAsync(cancellationToken);

        return Result<AuthTokens>.Success(tokens);
    }

    /// <summary>Replaces a refresh token with a new one. A token works only once.</summary>
    public async Task<Result<AuthTokens>> RefreshAsync(
        string refreshToken,
        ClientInfo client,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(refreshToken);
        ArgumentNullException.ThrowIfNull(client);

        var tokenHash = _refreshTokens.Hash(refreshToken);
        var userId = await FindSessionOwnerAsync(tokenHash, cancellationToken);

        if (userId is null)
        {
            return Result<AuthTokens>.Failure(AuthErrors.InvalidRefreshToken);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var user = await LockUserAsync(userId.Value, cancellationToken);
        var session = await _context.RefreshTokens
            .SingleAsync(token => token.TokenHash == tokenHash, cancellationToken);
        var now = _clock.UtcNow;

        // A replaced token that comes back means that someone else holds a copy of it.
        var isReused = session.ReplacedByTokenId is not null;

        if (isReused || (session.IsActive(now) && !user.IsActive))
        {
            await RevokeAllSessionsAsync(user.Id, now, cancellationToken);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result<AuthTokens>.Failure(AuthErrors.InvalidRefreshToken);
        }

        if (!session.IsActive(now))
        {
            return Result<AuthTokens>.Failure(AuthErrors.InvalidRefreshToken);
        }

        var device = client with { DeviceName = client.DeviceName ?? session.DeviceName };
        var (replacement, newRefreshToken) = StartSession(user, device, now);

        // The first save gives the new session its id.
        await _context.SaveChangesAsync(cancellationToken);
        session.Revoke(now);
        session.ReplacedByTokenId = replacement.Id;
        await _context.SaveChangesAsync(cancellationToken);
        var tokens = CreateSessionTokens(user, replacement, newRefreshToken);
        await transaction.CommitAsync(cancellationToken);

        return Result<AuthTokens>.Success(tokens);
    }

    /// <summary>Ends one session. An unknown or ended token is not an error.</summary>
    public async Task<Result> LogoutAsync(
        string refreshToken,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(refreshToken);

        var tokenHash = _refreshTokens.Hash(refreshToken);
        var userId = await FindSessionOwnerAsync(tokenHash, cancellationToken);

        if (userId is null)
        {
            return Result.Success();
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        await _userLock.AcquireAsync(userId.Value, cancellationToken);
        var session = await _context.RefreshTokens
            .SingleAsync(token => token.TokenHash == tokenHash, cancellationToken);

        session.Revoke(_clock.UtcNow);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result.Success();
    }

    /// <summary>
    /// Changes the password of the current user, ends all of their sessions
    /// and starts a new one for the calling device.
    /// </summary>
    public async Task<Result<AuthTokens>> ChangePasswordAsync(
        string currentPassword,
        string newPassword,
        ClientInfo client,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(currentPassword);
        ArgumentNullException.ThrowIfNull(newPassword);
        ArgumentNullException.ThrowIfNull(client);

        if (_currentUser.UserId is not int userId)
        {
            return Result<AuthTokens>.Failure(AuthErrors.NotSignedIn);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var user = await LockUserAsync(userId, cancellationToken);
        var now = _clock.UtcNow;

        if (!user.IsActive)
        {
            return Result<AuthTokens>.Failure(AuthErrors.AccountDisabled);
        }

        if (user.IsLockedOut(now))
        {
            return Result<AuthTokens>.Failure(AuthErrors.AccountLocked);
        }

        if (!PasswordMatches(user, currentPassword))
        {
            RegisterFailedAttempt(user, now);
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);

            return Result<AuthTokens>.Failure(AuthErrors.WrongCurrentPassword);
        }

        var violations = PasswordPolicy.Check(newPassword, user.UserName);

        if (violations.Count > 0)
        {
            return Result<AuthTokens>.Failure(WeakPassword(violations));
        }

        if (string.Equals(newPassword, currentPassword, StringComparison.Ordinal))
        {
            return Result<AuthTokens>.Failure(AuthErrors.PasswordUnchanged);
        }

        user.PasswordHash = _passwordHasher.Hash(newPassword);
        user.MustChangePassword = false;
        user.RegisterSuccessfulLogin(now);
        await RevokeAllSessionsAsync(user.Id, now, cancellationToken);
        var (session, refreshToken) = StartSession(user, client, now);
        Record(ActivityActions.UserPasswordChanged, user, ActivityActor.Of(user));
        await _context.SaveChangesAsync(cancellationToken);
        var tokens = CreateSessionTokens(user, session, refreshToken);
        await transaction.CommitAsync(cancellationToken);

        return Result<AuthTokens>.Success(tokens);
    }

    private static Error WeakPassword(IReadOnlyList<PasswordViolation> violations) =>
        Error.ValidationFields(
            new Dictionary<string, string[]>
            {
                [NewPasswordField] = violations.Select(violation => violation.ToString()).ToArray(),
            },
            "كلمة المرور الجديدة لا تحقق الشروط.");

    private static string? Truncate(string? value, int maxLength) =>
        value is null || value.Length <= maxLength ? value : value[..maxLength];

    private async Task<User> LockUserAsync(int userId, CancellationToken cancellationToken)
    {
        await _userLock.AcquireAsync(userId, cancellationToken);

        // Read after the lock, so the values are the latest ones.
        return await _context.Users.SingleAsync(user => user.Id == userId, cancellationToken);
    }

    private Task<int?> FindSessionOwnerAsync(string tokenHash, CancellationToken cancellationToken) =>
        _context.RefreshTokens
            .Where(token => token.TokenHash == tokenHash)
            .Select(token => token.UserId)
            .SingleOrDefaultAsync(cancellationToken);

    // Attempts while locked end earlier, so a lock is recorded once, when it begins.
    private void RegisterFailedAttempt(User user, DateTime now)
    {
        user.RegisterFailedLogin(now);

        if (user.IsLockedOut(now))
        {
            // Whoever guessed is not known to be the user, so the system is the actor.
            Record(ActivityActions.UserLockedOut, user, ActivityActor.Automatic(user.BranchId));
        }
    }

    private void Record(string action, User user, ActivityActor actor) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.User,
            user.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = actor,
        });

    private bool PasswordMatches(User user, string password) =>
        user.PasswordHash is null
            ? _unknownUserPassword.Verify(password)
            : _passwordHasher.Verify(password, user.PasswordHash);

    private (RefreshToken Session, string RefreshToken) StartSession(User user, ClientInfo client, DateTime now)
    {
        var refreshToken = _refreshTokens.Create();
        var session = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = _refreshTokens.Hash(refreshToken),
            CreatedAtUtc = now,
            ExpiresAtUtc = now + _settings.RefreshTokenLifetime,
            CreatedByIp = Truncate(client.IpAddress, MaxIpAddressLength),
            DeviceName = Truncate(client.DeviceName, MaxDeviceNameLength),
        };
        _context.RefreshTokens.Add(session);
        return (session, refreshToken);
    }

    // Only issue an access token once the new session has its persistent id.
    private AuthTokens CreateSessionTokens(User user, RefreshToken session, string refreshToken)
    {
        var accessToken = _tokenService.CreateAccessToken(user, session.Id);
        var authUser = new AuthUser(
            user.Id,
            user.FullName,
            user.UserName,
            user.UserType,
            user.BranchId,
            user.MustChangePassword);

        return new AuthTokens(
            accessToken.Value,
            accessToken.ExpiresAtUtc,
            refreshToken,
            session.ExpiresAtUtc,
            authUser);
    }

    private async Task RevokeAllSessionsAsync(int userId, DateTime now, CancellationToken cancellationToken)
    {
        var sessions = await _context.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var session in sessions)
        {
            session.Revoke(now);
        }
    }
}
