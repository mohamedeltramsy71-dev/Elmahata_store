namespace Elmahata.Application.Shifts;

/// <summary>What the activity log keeps about an attempt to close a shift.</summary>
internal sealed record ShiftCount(
    decimal ActualCash,
    decimal ExpectedCash,
    decimal Difference,
    string? Notes);
