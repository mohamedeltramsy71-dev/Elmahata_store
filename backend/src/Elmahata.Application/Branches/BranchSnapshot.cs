using Elmahata.Domain.Branches;

namespace Elmahata.Application.Branches;

/// <summary>What the activity log keeps about a branch.</summary>
internal sealed record BranchSnapshot(string Name, string? Address, string? Phone, bool IsActive)
{
    public static BranchSnapshot Of(Branch branch) =>
        new(branch.Name, branch.Address, branch.Phone, branch.IsActive);
}
