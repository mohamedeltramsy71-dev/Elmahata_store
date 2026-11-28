using Elmahata.Domain.Branches;
using Elmahata.Domain.Common;

namespace Elmahata.Domain.Terminals;

/// <summary>A cashier machine.</summary>
public class Terminal : AuditableEntity, IBranchOwned
{
    public int Id { get; set; }

    public int BranchId { get; set; }

    public Branch Branch { get; set; } = null!;

    public string Name { get; set; } = string.Empty;

    /// <summary>Generated on the machine's first run and unique across machines.</summary>
    public string MachineKey { get; set; } = string.Empty;

    public bool IsActive { get; set; } = true;
}
