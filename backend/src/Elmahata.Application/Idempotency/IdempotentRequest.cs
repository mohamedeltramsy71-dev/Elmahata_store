namespace Elmahata.Application.Idempotency;

/// <summary>What makes a request the same as an earlier one that used its key.</summary>
public sealed record IdempotentRequest(int UserId, string Key, string Method, string Path, string RequestHash);
