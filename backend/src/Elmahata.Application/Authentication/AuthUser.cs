using Elmahata.Domain.Identity;

namespace Elmahata.Application.Authentication;

/// <summary>The signed in user as returned to the client.</summary>
public sealed record AuthUser(
    int Id,
    string FullName,
    string UserName,
    UserType UserType,
    int? BranchId,
    bool MustChangePassword);
