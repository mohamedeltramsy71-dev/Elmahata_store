using Elmahata.Domain.Identity;

namespace Elmahata.Application.Authorization;

public sealed record PermissionDefinition(
    string Code,
    PermissionScope Scope,
    string Module,
    string Page,
    PermissionAction Action,
    string NameAr,
    bool IsOwnerOnly = false);
