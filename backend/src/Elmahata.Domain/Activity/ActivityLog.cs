using Elmahata.Domain.Common;
using Elmahata.Domain.Identity;

namespace Elmahata.Domain.Activity;

/// <summary>An audit record. Records are only added, never changed or deleted.</summary>
public class ActivityLog : IAppendOnly
{
    public long Id { get; init; }

    public DateTime CreatedAtUtc { get; init; }

    /// <summary>Null for automatic operations.</summary>
    public int? UserId { get; init; }

    public User? User { get; init; }

    public int? BranchId { get; init; }

    public int? TerminalId { get; init; }

    public string Action { get; init; } = string.Empty;

    public string EntityType { get; init; } = string.Empty;

    public string? EntityId { get; init; }

    /// <summary>JSON snapshot before the change.</summary>
    public string? OldValues { get; init; }

    /// <summary>JSON snapshot after the change.</summary>
    public string? NewValues { get; init; }

    public string? Reason { get; init; }

    public string? IpAddress { get; init; }
}
