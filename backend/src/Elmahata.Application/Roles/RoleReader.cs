using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Roles;

/// <summary>Reads roles. The roles of the owner are never shown.</summary>
public sealed class RoleReader
{
    private readonly IAppDbContext _context;

    public RoleReader(IAppDbContext context)
    {
        _context = context;
    }

    /// <summary>Every role, or the roles of one application, ordered by name.</summary>
    public async Task<IReadOnlyList<RoleListItem>> ListAsync(
        PermissionScope? scope,
        CancellationToken cancellationToken = default)
    {
        var roles = _context.Roles
            .AsNoTracking()
            .Where(role => role.Name != SystemRoles.Owner);

        if (scope is PermissionScope wanted)
        {
            roles = roles.Where(role => role.Scope == wanted);
        }

        return await roles
            .OrderBy(role => role.Scope)
            .ThenBy(role => role.Name)
            .Select(role => new RoleListItem(
                role.Id,
                role.Name,
                role.Scope,
                role.IsSystem,
                role.Description))
            .ToListAsync(cancellationToken);
    }

    public async Task<Result<RoleDetails>> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var role = await _context.Roles
            .AsNoTracking()
            .Where(item => item.Id == id && item.Name != SystemRoles.Owner)
            .SingleOrDefaultAsync(cancellationToken);

        if (role is null)
        {
            return Result<RoleDetails>.Failure(RoleErrors.NotFound);
        }

        var permissions = await _context.RolePermissions
            .AsNoTracking()
            .Where(link => link.RoleId == id)
            .OrderBy(link => link.Permission.Code)
            .Select(link => link.Permission.Code)
            .ToListAsync(cancellationToken);

        return Result<RoleDetails>.Success(new RoleDetails(
            role.Id,
            role.Name,
            role.Scope,
            role.IsSystem,
            role.Description,
            permissions));
    }
}
