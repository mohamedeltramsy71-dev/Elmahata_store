namespace Elmahata.API.Versioning;

/// <param name="MinClientVersion">Older clients must be updated before they can be used.</param>
public sealed record AppInfoResponse(string ServerVersion, string MinClientVersion);
