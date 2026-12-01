using Elmahata.Domain.Terminals;

namespace Elmahata.Application.Terminals;

/// <summary>What the activity log keeps about a terminal.</summary>
internal sealed record TerminalSnapshot(int BranchId, string Name, string MachineKey, bool IsActive)
{
    public static TerminalSnapshot Of(Terminal terminal) =>
        new(terminal.BranchId, terminal.Name, terminal.MachineKey, terminal.IsActive);
}
