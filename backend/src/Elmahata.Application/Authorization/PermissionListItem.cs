using Elmahata.Domain.Identity;

namespace Elmahata.Application.Authorization;

/// <summary>A permission as offered to the owner when preparing a user or a role.</summary>
public sealed record PermissionListItem(
    string Code,
    PermissionScope Scope,
    string Module,
    string Page,
    PermissionAction Action,
    string NameAr,
    bool IsOwnerOnly);
