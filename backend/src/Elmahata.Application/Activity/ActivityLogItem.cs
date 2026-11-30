using System.Text.Json;
using System.Text.Json.Serialization;

namespace Elmahata.Application.Activity;

/// <summary>One record as clients read it.</summary>
public sealed record ActivityLogItem(
    long Id,
    DateTime CreatedAtUtc,
    int? UserId,
    string? UserFullName,
    int? BranchId,
    int? TerminalId,
    string Action,
    string EntityType,
    string? EntityId,
    string? Reason,
    string? IpAddress)
{
    /// <summary>Absent when there are none, or when the list was not asked for them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? OldValues { get; init; }

    /// <summary>Absent in the same cases.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public JsonElement? NewValues { get; init; }
}
