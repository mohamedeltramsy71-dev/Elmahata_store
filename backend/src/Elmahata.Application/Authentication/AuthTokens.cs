namespace Elmahata.Application.Authentication;

/// <summary>A new session.</summary>
public sealed record AuthTokens(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    AuthUser User)
{
    /// <summary>Keeps the tokens out of logs.</summary>
    public override string ToString() => nameof(AuthTokens);
}
