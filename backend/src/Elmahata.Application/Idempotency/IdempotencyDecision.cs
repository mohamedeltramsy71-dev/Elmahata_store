namespace Elmahata.Application.Idempotency;

public enum IdempotencyDecision
{
    /// <summary>The operation ran now.</summary>
    Executed = 1,

    /// <summary>The operation ran before, so its answer is repeated.</summary>
    Replayed = 2,

    /// <summary>The key belongs to a different request.</summary>
    KeyReused = 3,
}
