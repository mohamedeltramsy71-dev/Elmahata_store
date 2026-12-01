using Elmahata.Domain.Shifts;

namespace Elmahata.Application.Shifts;

/// <summary>A shift with its notes. The expected amount exists only once it is closed.</summary>
public sealed record ShiftDetails(
    long Id,
    int BranchId,
    int TerminalId,
    string TerminalName,
    int CashierId,
    string CashierName,
    ShiftStatus Status,
    DateTime OpenedAtUtc,
    decimal OpeningCash,
    DateTime? ClosedAtUtc,
    int? ClosedById,
    string? ClosedByName,
    decimal? ExpectedCash,
    decimal? ActualCash,
    decimal? Difference,
    string? Notes)
{
    /// <summary>Every attempt to close the shift, oldest first. Only the owner gets them.</summary>
    public IReadOnlyList<ShiftCloseAttempt>? CloseAttempts { get; init; }
}
