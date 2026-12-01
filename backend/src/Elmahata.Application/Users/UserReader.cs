using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Users;

/// <summary>Reads staff accounts. Password data is never read.</summary>
public sealed class UserReader
{
    private readonly IAppDbContext _context;
    private readonly IClock _clock;

    public UserReader(IAppDbContext context, IClock clock)
    {
        _context = context;
        _clock = clock;
    }

    /// <summary>One page of the matching users, ordered by name.</summary>
    public async Task<PagedResult<UserListItem>> ListAsync(
        UserListQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var users = Filter(_context.Users.AsNoTracking(), query);
        var totalCount = await users.CountAsync(cancellationToken);
        var items = await users
            .OrderBy(user => user.FullName)
            .ThenBy(user => user.Id)
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(user => new UserListItem(
                user.Id,
                user.FullName,
                user.UserName,
                user.UserType,
                user.BranchId,
                user.IsActive,
                user.LastLoginAtUtc))
            .ToListAsync(cancellationToken);

        return new PagedResult<UserListItem>(items, query.Page, query.PageSize, totalCount);
    }

    public async Task<Result<UserDetails>> GetAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var user = await _context.Users
            .AsNoTracking()
            .Where(item => item.Id == id)
            .Select(item => new
            {
                item.FullName,
                item.UserName,
                item.Email,
                item.PhoneNumber,
                item.UserType,
                item.BranchId,
                BranchName = item.Branch != null ? item.Branch.Name : null,
                item.IsActive,
                item.LockoutEndUtc,
                item.MustChangePassword,
                item.LastLoginAtUtc,
                item.CreatedAtUtc,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return Result<UserDetails>.Failure(UserErrors.NotFound);
        }

        var roles = await _context.UserRoles
            .AsNoTracking()
            .Where(link => link.UserId == id)
            .OrderBy(link => link.Role.Name)
            .Select(link => new UserRoleItem(link.RoleId, link.Role.Name))
            .ToListAsync(cancellationToken);
        var permissions = await _context.UserPermissions
            .AsNoTracking()
            .Where(link => link.UserId == id)
            .OrderBy(link => link.Permission.Code)
            .Select(link => new UserPermissionItem(link.Permission.Code, link.Effect))
            .ToListAsync(cancellationToken);

        return Result<UserDetails>.Success(new UserDetails(
            id,
            user.FullName,
            user.UserName,
            user.Email,
            user.PhoneNumber,
            user.UserType,
            user.BranchId,
            user.BranchName,
            user.IsActive,
            user.LockoutEndUtc > _clock.UtcNow,
            user.MustChangePassword,
            user.LastLoginAtUtc,
            user.CreatedAtUtc,
            roles,
            permissions));
    }

    private static IQueryable<User> Filter(IQueryable<User> users, UserListQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            var name = query.Search.Trim();
            var userName = User.NormalizeUserName(name);
            users = users.Where(user => user.FullName.Contains(name) || user.UserName.Contains(userName));
        }

        if (query.UserType is UserType userType)
        {
            users = users.Where(user => user.UserType == userType);
        }

        if (query.IsActive is bool isActive)
        {
            users = users.Where(user => user.IsActive == isActive);
        }

        return users;
    }
}
