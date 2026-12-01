namespace Elmahata.Application.Branches;

public sealed record BranchDetails(
    int Id,
    string Name,
    string? Address,
    string? Phone,
    bool IsMain,
    bool IsActive);
