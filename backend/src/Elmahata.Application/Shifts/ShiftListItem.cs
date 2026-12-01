using Elmahata.Domain.Shifts;

namespace Elmahata.Application.Shifts;

/// <summary>A shift as shown in the list. The closing amounts are empty while it is open.</summary>
public sealed record ShiftListItem(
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
    decimal? ExpectedCash,
    decimal? ActualCash,
    decimal? Difference);
