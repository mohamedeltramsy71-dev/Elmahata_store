namespace Elmahata.Application.Abstractions;

/// <summary>The user behind the current operation.</summary>
public interface ICurrentUser
{
    bool IsAuthenticated { get; }

    /// <summary>Null for anonymous and system operations.</summary>
    int? UserId { get; }

    /// <summary>The branch the user is limited to, if any.</summary>
    int? BranchId { get; }

    /// <summary>
    /// Explicit flag for cross branch access, so that a missing branch
    /// never grants access to every branch by accident.
    /// </summary>
    bool HasAllBranchAccess { get; }
}
