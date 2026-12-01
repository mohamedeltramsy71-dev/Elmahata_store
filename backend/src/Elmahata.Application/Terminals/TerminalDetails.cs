namespace Elmahata.Application.Terminals;

/// <summary>A terminal. The machine key is only listed for the owner.</summary>
public sealed record TerminalDetails(
    int Id,
    int BranchId,
    string Name,
    string? MachineKey,
    bool IsActive);
