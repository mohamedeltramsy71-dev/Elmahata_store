namespace Elmahata.Domain.Common;

/// <summary>
/// Marks operational data that belongs to exactly one branch and is isolated by it.
/// </summary>
public interface IBranchOwned
{
    int BranchId { get; set; }
}
