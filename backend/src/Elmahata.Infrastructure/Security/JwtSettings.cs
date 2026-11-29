namespace Elmahata.Infrastructure.Security;

public sealed class JwtSettings
{
    public const string SectionName = "Jwt";
    public const int MinSigningKeyLength = 32;
    public const int MaxRefreshTokenDays = 365;

    /// <summary>A secret: user secrets in development, an environment variable in production.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public string Issuer { get; set; } = "Elmahata";

    public string Audience { get; set; } = "Elmahata.Clients";

    /// <summary>How long a session lasts without being refreshed.</summary>
    public int RefreshTokenDays { get; set; } = 14;
}
