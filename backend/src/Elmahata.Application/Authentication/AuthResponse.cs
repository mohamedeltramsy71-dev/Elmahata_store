namespace Elmahata.Application.Authentication;

/// <summary>A new session as sent to the client.</summary>
/// <param name="RefreshToken">Null when the token travels in a cookie.</param>
public sealed record AuthResponse(
    string AccessToken,
    DateTime AccessTokenExpiresAtUtc,
    string? RefreshToken,
    DateTime RefreshTokenExpiresAtUtc,
    AuthUser User)
{
    public static AuthResponse From(AuthTokens tokens, bool includeRefreshToken)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        return new AuthResponse(
            tokens.AccessToken,
            tokens.AccessTokenExpiresAtUtc,
            includeRefreshToken ? tokens.RefreshToken : null,
            tokens.RefreshTokenExpiresAtUtc,
            tokens.User);
    }

    /// <summary>Keeps the tokens out of logs.</summary>
    public override string ToString() => nameof(AuthResponse);
}
