namespace Elmahata.Infrastructure.Security;

public sealed class PiiEncryptionSettings
{
    public const string SectionName = "Security";
    public const int MinKeyLength = 32;

    /// <summary>A secret: user secrets in development, an environment variable in production.</summary>
    public string PiiEncryptionKey { get; set; } = string.Empty;
}
