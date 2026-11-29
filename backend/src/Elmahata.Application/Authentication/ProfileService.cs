using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Authentication;

public sealed class ProfileService
{
    private readonly IAppDbContext _context;
    private readonly ICurrentUser _currentUser;
    private readonly PermissionService _permissions;

    public ProfileService(IAppDbContext context, ICurrentUser currentUser, PermissionService permissions)
    {
        _context = context;
        _currentUser = currentUser;
        _permissions = permissions;
    }

    public async Task<Result<UserProfile>> GetCurrentAsync(CancellationToken cancellationToken = default)
    {
        if (_currentUser.UserId is not int userId)
        {
            return Result<UserProfile>.Failure(AuthErrors.NotSignedIn);
        }

        var user = await _context.Users
            .Where(item => item.Id == userId)
            .Select(item => new AuthUser(
                item.Id,
                item.FullName,
                item.UserName,
                item.UserType,
                item.BranchId,
                item.MustChangePassword))
            .SingleOrDefaultAsync(cancellationToken);
        var access = await _permissions.GetAccessAsync(userId, cancellationToken);

        if (user is null || access is null)
        {
            return Result<UserProfile>.Failure(AuthErrors.NotSignedIn);
        }

        return Result<UserProfile>.Success(
            new UserProfile(user, access.Permissions.Order(StringComparer.Ordinal).ToList()));
    }
}
