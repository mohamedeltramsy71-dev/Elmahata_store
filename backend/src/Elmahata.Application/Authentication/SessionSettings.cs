namespace Elmahata.Application.Authentication;

/// <param name="RefreshTokenLifetime">Starts again every time the token is refreshed.</param>
public sealed record SessionSettings(TimeSpan RefreshTokenLifetime);
