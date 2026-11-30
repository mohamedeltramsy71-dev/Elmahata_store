namespace Elmahata.Application.Idempotency;

/// <summary>The earlier answer is present only when the operation was not run again.</summary>
public sealed record IdempotencyOutcome(IdempotencyDecision Decision, StoredResponse? Previous = null);
