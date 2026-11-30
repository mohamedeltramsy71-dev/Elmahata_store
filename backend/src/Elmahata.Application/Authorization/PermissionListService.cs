using Elmahata.Application.Abstractions;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Authorization;

/// <summary>Lists the permission catalog.</summary>
public sealed class PermissionListService
{
    private readonly IAppDbContext _context;

    public PermissionListService(IAppDbContext context)
    {
        _context = context;
    }

    public async Task<IReadOnlyList<PermissionListItem>> ListAsync(
        CancellationToken cancellationToken = default) =>
        await _context.Permissions
            .AsNoTracking()
            .OrderBy(permission => permission.Id)
            .Select(permission => new PermissionListItem(
                permission.Code,
                permission.Scope,
                permission.Module,
                permission.Page,
                permission.Action,
                permission.NameAr,
                permission.IsOwnerOnly))
            .ToListAsync(cancellationToken);
}
