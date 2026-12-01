namespace Elmahata.Application.Shifts;

/// <summary>One count sent to close a shift, whether it was accepted or not.</summary>
public sealed record ShiftCloseAttempt(
    DateTime AtUtc,
    int? UserId,
    string? UserName,
    decimal ActualCash,
    decimal ExpectedCash,
    decimal Difference,
    string? Notes,
    bool Accepted);
