namespace Elmahata.API.Versioning;

public sealed class ClientVersionSettings
{
    public const string SectionName = "Api";

    /// <summary>The oldest client that may use the API. Changing it needs a restart.</summary>
    public string MinClientVersion { get; set; } = "1.0.0";
}
