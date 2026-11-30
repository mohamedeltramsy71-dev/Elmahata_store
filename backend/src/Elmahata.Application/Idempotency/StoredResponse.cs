namespace Elmahata.Application.Idempotency;

/// <summary>The answer of a successful operation. The body is JSON, or null when there is none.</summary>
public sealed record StoredResponse(int StatusCode, string? Body);
