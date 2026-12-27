namespace Elmahata.API.Security;

/// <summary>How many requests one address may send in a minute.</summary>
public sealed class RateLimitSettings
{
    public const string SectionName = "RateLimits";

    public int LoginPerMinute { get; set; } = 5;

    public int RefreshPerMinute { get; set; } = 30;

    /// <summary>Counts every request, including the two above.</summary>
    public int GeneralPerMinute { get; set; } = 300;

    /// <summary>Additional per-account limit, across all client addresses and sessions.</summary>
    public int IdentityPerMinute { get; set; } = 300;

    public bool IsValid() => LoginPerMinute >= 1 && RefreshPerMinute >= 1 &&
        GeneralPerMinute >= 1 && IdentityPerMinute >= 1;
}
