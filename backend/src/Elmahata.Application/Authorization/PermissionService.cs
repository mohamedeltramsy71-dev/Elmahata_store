using Elmahata.Application.Abstractions;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Authorization;

/// <summary>
/// Reads permissions from the database, so a change applies to the very next request.
/// One instance serves one request and reads a user only once.
/// </summary>
public sealed class PermissionService
{
    private readonly IAppDbContext _context;
    private (int UserId, UserAccess? Access)? _lastRead;

    public PermissionService(IAppDbContext context)
    {
        _context = context;
    }

    /// <summary>Returns null when the user does not exist.</summary>
    public async Task<UserAccess?> GetAccessAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (_lastRead is { } lastRead && lastRead.UserId == userId)
        {
            return lastRead.Access;
        }

        var access = await ReadAccessAsync(userId, cancellationToken);
        _lastRead = (userId, access);

        return access;
    }

    private async Task<UserAccess?> ReadAccessAsync(int userId, CancellationToken cancellationToken)
    {
        var user = await _context.Users
            .Where(item => item.Id == userId)
            .Select(item => new { item.UserType, item.IsActive, item.MustChangePassword })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return null;
        }

        var permissions = new HashSet<string>(StringComparer.Ordinal);

        if (user.IsActive)
        {
            switch (user.UserType)
            {
                case UserType.Owner:
                    // The owner can do everything, whatever the roles say.
                    permissions.UnionWith(await _context.Permissions
                        .Select(permission => permission.Code)
                        .ToListAsync(cancellationToken));
                    break;
                case UserType.DesktopStaff:
                    await AddStaffPermissionsAsync(
                        permissions, userId, PermissionScope.Desktop, cancellationToken);
                    break;
                case UserType.WebStaff:
                    await AddStaffPermissionsAsync(
                        permissions, userId, PermissionScope.Web, cancellationToken);
                    break;
            }
        }

        return new UserAccess(user.IsActive, user.MustChangePassword, permissions);
    }

    // Roles plus allowed minus denied. Staff only get permissions of their own application,
    // and never the ones reserved for the owner.
    private async Task AddStaffPermissionsAsync(
        HashSet<string> permissions,
        int userId,
        PermissionScope scope,
        CancellationToken cancellationToken)
    {
        var fromRoles = await _context.UserRoles
            .Where(link => link.UserId == userId && link.Role.Scope == scope)
            .SelectMany(link => link.Role.RolePermissions)
            .Select(link => link.Permission)
            .Where(permission => permission.Scope == scope && !permission.IsOwnerOnly)
            .Select(permission => permission.Code)
            .ToListAsync(cancellationToken);

        var direct = await _context.UserPermissions
            .Where(link => link.UserId == userId
                && link.Permission.Scope == scope
                && !link.Permission.IsOwnerOnly)
            .Select(link => new { link.Permission.Code, link.Effect })
            .ToListAsync(cancellationToken);

        permissions.UnionWith(fromRoles);
        permissions.UnionWith(direct
            .Where(item => item.Effect == PermissionEffect.Allow)
            .Select(item => item.Code));
        permissions.ExceptWith(direct
            .Where(item => item.Effect == PermissionEffect.Deny)
            .Select(item => item.Code));
    }
}
