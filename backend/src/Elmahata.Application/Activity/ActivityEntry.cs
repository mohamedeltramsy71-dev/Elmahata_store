namespace Elmahata.Application.Activity;

/// <summary>One operation to record.</summary>
public sealed record ActivityEntry(string Action, string EntityType, string? EntityId = null)
{
    /// <summary>The values before the change. Never an entity, and never a secret or a file.</summary>
    public object? OldValues { get; init; }

    /// <summary>The values after the change, with the same limits.</summary>
    public object? NewValues { get; init; }

    public string? Reason { get; init; }

    /// <summary>The current user, unless something else is stated here.</summary>
    public ActivityActor? Actor { get; init; }
}
