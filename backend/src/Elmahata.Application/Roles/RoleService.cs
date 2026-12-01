using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Roles;

/// <summary>
/// Changes made by the owner to roles. A change applies to the next request of every
/// user who has the role.
/// </summary>
public sealed class RoleService
{
    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;
    private readonly RoleReader _reader;

    public RoleService(IAppDbContext context, IActivityLogger activity, RoleReader reader)
    {
        _context = context;
        _activity = activity;
        _reader = reader;
    }

    public async Task<Result<RoleDetails>> CreateAsync(
        CreateRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Scope is not PermissionScope scope || !Enum.IsDefined(scope))
        {
            return Result<RoleDetails>.Failure(RoleErrors.InvalidScope);
        }

        var name = request.Name.Trim();
        var nameError = await CheckNameAsync(name, scope, exceptRoleId: null, cancellationToken);

        if (nameError is not null)
        {
            return Result<RoleDetails>.Failure(nameError);
        }

        var catalog = await _context.Permissions.ToListAsync(cancellationToken);
        var (permissions, permissionError) = ReadPermissions(request, scope, catalog);

        if (permissionError is not null)
        {
            return Result<RoleDetails>.Failure(permissionError);
        }

        var role = new Role { Name = name, Scope = scope, Description = request.Description };

        foreach (var permission in permissions)
        {
            role.RolePermissions.Add(new RolePermission { PermissionId = permission.Id });
        }

        // Two saves in one transaction, because the record needs the id of the new role.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.Roles.Add(role);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.RoleCreated,
                role.Id,
                oldValues: null,
                newValues: RoleSnapshot.Of(role, permissions.Select(permission => permission.Code)));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return await _reader.GetAsync(role.Id, cancellationToken);
    }

    /// <summary>
    /// Changes the name, description and permissions of a role. Its scope stays as it is,
    /// and a system role also keeps its name.
    /// </summary>
    public async Task<Result<RoleDetails>> UpdateAsync(
        int id,
        UpdateRoleRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var role = await FindAsync(id, cancellationToken);

        if (role is null)
        {
            return Result<RoleDetails>.Failure(RoleErrors.NotFound);
        }

        var name = request.Name.Trim();

        if (role.IsSystem && !string.Equals(name, role.Name, StringComparison.Ordinal))
        {
            return Result<RoleDetails>.Failure(RoleErrors.SystemRoleLocked);
        }

        var nameError = await CheckNameAsync(name, role.Scope, id, cancellationToken);

        if (nameError is not null)
        {
            return Result<RoleDetails>.Failure(nameError);
        }

        var catalog = await _context.Permissions.ToListAsync(cancellationToken);
        var (permissions, permissionError) = ReadPermissions(request, role.Scope, catalog);

        if (permissionError is not null)
        {
            return Result<RoleDetails>.Failure(permissionError);
        }

        var links = await ReadLinksAsync(id, cancellationToken);
        var before = RoleSnapshot.Of(role, CodesOf(links, catalog));

        role.Name = name;
        role.Description = request.Description;

        var after = RoleSnapshot.Of(role, permissions.Select(permission => permission.Code));

        if (!after.Matches(before))
        {
            ReplacePermissions(id, links, permissions);
            Record(ActivityActions.RoleUpdated, id, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return await _reader.GetAsync(id, cancellationToken);
    }

    /// <summary>Deletes a role that no user has, whether the user is active or not.</summary>
    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var role = await FindAsync(id, cancellationToken);

        if (role is null)
        {
            return Result.Failure(RoleErrors.NotFound);
        }

        if (role.IsSystem)
        {
            return Result.Failure(RoleErrors.SystemRoleLocked);
        }

        if (await _context.UserRoles.AnyAsync(link => link.RoleId == id, cancellationToken))
        {
            return Result.Failure(RoleErrors.InUse);
        }

        var catalog = await _context.Permissions.ToListAsync(cancellationToken);
        var links = await ReadLinksAsync(id, cancellationToken);

        Record(
            ActivityActions.RoleDeleted,
            id,
            oldValues: RoleSnapshot.Of(role, CodesOf(links, catalog)),
            newValues: null);

        // The permissions of the role are removed together with it.
        _context.Roles.Remove(role);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private static bool IsOwnerName(string name) =>
        string.Equals(name, SystemRoles.Owner, StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<string> CodesOf(
        IReadOnlyList<RolePermission> links,
        IReadOnlyList<Permission> catalog) =>
        catalog
            .Where(permission => links.Any(link => link.PermissionId == permission.Id))
            .Select(permission => permission.Code);

    private static (List<Permission> Permissions, Error? Error) ReadPermissions(
        RoleDetailsRequest request,
        PermissionScope scope,
        IReadOnlyList<Permission> catalog)
    {
        var byCode = catalog.ToDictionary(permission => permission.Code, StringComparer.Ordinal);
        var permissions = new List<Permission>();

        foreach (var code in request.Permissions ?? [])
        {
            if (code is null || !byCode.TryGetValue(code, out var permission))
            {
                return (permissions, RoleErrors.InvalidPermission);
            }

            if (permission.IsOwnerOnly)
            {
                return (permissions, RoleErrors.OwnerOnlyPermission);
            }

            if (permission.Scope != scope)
            {
                return (permissions, RoleErrors.InvalidPermission);
            }

            if (permissions.Contains(permission))
            {
                return (permissions, RoleErrors.RepeatedPermission);
            }

            permissions.Add(permission);
        }

        return (permissions, null);
    }

    // The role of the owner is answered as if it did not exist.
    private async Task<Role?> FindAsync(int id, CancellationToken cancellationToken)
    {
        var role = await _context.Roles.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        return role is null || IsOwnerName(role.Name) ? null : role;
    }

    // Names are unique within an application. The database ignores the letter case.
    private async Task<Error?> CheckNameAsync(
        string name,
        PermissionScope scope,
        int? exceptRoleId,
        CancellationToken cancellationToken)
    {
        if (IsOwnerName(name))
        {
            return RoleErrors.ReservedName;
        }

        var isTaken = await _context.Roles.AnyAsync(
            role => role.Scope == scope && role.Name == name && role.Id != exceptRoleId,
            cancellationToken);

        return isTaken ? RoleErrors.NameTaken : null;
    }

    private Task<List<RolePermission>> ReadLinksAsync(int roleId, CancellationToken cancellationToken) =>
        _context.RolePermissions
            .Where(link => link.RoleId == roleId)
            .ToListAsync(cancellationToken);

    // Rows that stay are left alone, because a removed key cannot be added in the same save.
    private void ReplacePermissions(
        int roleId,
        IReadOnlyList<RolePermission> links,
        IReadOnlyList<Permission> wanted)
    {
        foreach (var link in links.Where(link => wanted.All(item => item.Id != link.PermissionId)))
        {
            _context.RolePermissions.Remove(link);
        }

        foreach (var permission in wanted.Where(item => links.All(link => link.PermissionId != item.Id)))
        {
            _context.RolePermissions.Add(
                new RolePermission { RoleId = roleId, PermissionId = permission.Id });
        }
    }

    private void Record(string action, int roleId, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.Role,
            roleId.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}
