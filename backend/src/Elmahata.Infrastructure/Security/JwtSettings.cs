namespace Elmahata.Infrastructure.Security;

public sealed class JwtSettings
{
    public const string SectionName = "Jwt";
    public const int MinSigningKeyLength = 32;

    /// <summary>A secret: user secrets in development, an environment variable in production.</summary>
    public string SigningKey { get; set; } = string.Empty;

    public string Issuer { get; set; } = "Elmahata";

    public string Audience { get; set; } = "Elmahata.Clients";
}
