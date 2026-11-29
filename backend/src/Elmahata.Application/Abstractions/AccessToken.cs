namespace Elmahata.Application.Abstractions;

public sealed record AccessToken(string Value, DateTime ExpiresAtUtc);
