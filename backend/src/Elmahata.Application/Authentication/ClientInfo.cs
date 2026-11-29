namespace Elmahata.Application.Authentication;

/// <summary>Where a request comes from. Both values are optional.</summary>
public sealed record ClientInfo(string? IpAddress = null, string? DeviceName = null);
