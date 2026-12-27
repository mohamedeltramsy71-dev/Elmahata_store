using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Shifts;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Users;

/// <summary>
/// Changes made by the owner to staff accounts. A change to an existing account runs in a
/// transaction that locks the user first, so it cannot cross a sign in of the same account.
/// </summary>
public sealed class UserService
{
    private readonly IAppDbContext _context;
    private readonly IUserLock _userLock;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITemporaryPasswordGenerator _temporaryPasswords;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;
    private readonly IActivityLogger _activity;
    private readonly UserReader _reader;

    public UserService(
        IAppDbContext context,
        IUserLock userLock,
        IPasswordHasher passwordHasher,
        ITemporaryPasswordGenerator temporaryPasswords,
        IClock clock,
        ICurrentUser currentUser,
        IActivityLogger activity,
        UserReader reader)
    {
        _context = context;
        _userLock = userLock;
        _passwordHasher = passwordHasher;
        _temporaryPasswords = temporaryPasswords;
        _clock = clock;
        _currentUser = currentUser;
        _activity = activity;
        _reader = reader;
    }

    /// <summary>Creates a staff account with a temporary password.</summary>
    public async Task<Result<CreatedUser>> CreateAsync(
        CreateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The owner account is only created when the system is set up.
        if (request.UserType is not (UserType.DesktopStaff or UserType.WebStaff))
        {
            return Result<CreatedUser>.Failure(UserErrors.UserTypeNotAllowed);
        }

        var userType = request.UserType.Value;
        var userName = User.NormalizeUserName(request.UserName);

        if (await _context.Users.AnyAsync(user => user.UserName == userName, cancellationToken))
        {
            return Result<CreatedUser>.Failure(UserErrors.UserNameTaken);
        }

        if (await IsEmailTakenAsync(request.Email, exceptUserId: null, cancellationToken))
        {
            return Result<CreatedUser>.Failure(UserErrors.EmailTaken);
        }

        var (branchId, branchError) = await ResolveBranchAsync(
            userType,
            request.BranchId,
            currentBranchId: null,
            cancellationToken);

        if (branchError is not null)
        {
            return Result<CreatedUser>.Failure(branchError);
        }

        var roles = await FindRolesAsync(userType, request.RoleIds ?? [], cancellationToken);

        if (roles is null)
        {
            return Result<CreatedUser>.Failure(UserErrors.InvalidRoles);
        }

        var temporaryPassword = _temporaryPasswords.Create(userName);
        var user = new User
        {
            FullName = request.FullName.Trim(),
            UserName = userName,
            Email = request.Email,
            PhoneNumber = request.PhoneNumber,
            UserType = userType,
            BranchId = branchId,
            PasswordHash = _passwordHasher.Hash(temporaryPassword),
            MustChangePassword = true,
        };

        foreach (var role in roles)
        {
            user.UserRoles.Add(new UserRole { RoleId = role.Id });
        }

        // Two saves in one transaction, because the record needs the id of the new user.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.Users.Add(user);
            await _context.SaveChangesAsync(cancellationToken);
            Record(
                ActivityActions.UserCreated,
                user.Id,
                oldValues: null,
                newValues: UserSnapshot.Of(user, roles.Select(role => role.Name)));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var details = await _reader.GetAsync(user.Id, cancellationToken);

        return Result<CreatedUser>.Success(new CreatedUser(details.Value, temporaryPassword));
    }

    /// <summary>
    /// Changes the details, branch and roles of a user. The user name and type stay as they are.
    /// An access token with the previous branch is rejected; refresh issues the current branch.
    /// </summary>
    public async Task<Result<UserDetails>> UpdateAsync(
        int id,
        UpdateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            var user = await LockUserAsync(id, cancellationToken);

            if (user is null)
            {
                return Result<UserDetails>.Failure(UserErrors.NotFound);
            }

            var links = await _context.UserRoles
                .Where(link => link.UserId == id)
                .ToListAsync(cancellationToken);
            var allRoles = await _context.Roles.ToListAsync(cancellationToken);
            var oldRoles = allRoles.Where(role => links.Any(link => link.RoleId == role.Id)).ToList();
            var before = UserSnapshot.Of(user, oldRoles.Select(role => role.Name));
            var requestedRoleIds = (request.RoleIds ?? []).Distinct().ToList();
            var newRoles = oldRoles;
            var branchId = user.BranchId;

            if (user.UserType == UserType.Owner)
            {
                // Only the name, email and phone of the owner can change. Sending back
                // the roles the owner already has is not a change.
                var keepsRoles = requestedRoleIds.Count == 0
                    || (requestedRoleIds.Count == links.Count
                        && links.All(link => requestedRoleIds.Contains(link.RoleId)));

                if (request.BranchId is not null || !keepsRoles)
                {
                    return Result<UserDetails>.Failure(UserErrors.OwnerProtected);
                }
            }
            else
            {
                var (resolved, branchError) = await ResolveBranchAsync(
                    user.UserType,
                    request.BranchId,
                    user.BranchId,
                    cancellationToken);

                if (branchError is not null)
                {
                    return Result<UserDetails>.Failure(branchError);
                }

                var found = await FindRolesAsync(user.UserType, requestedRoleIds, cancellationToken);

                if (found is null)
                {
                    return Result<UserDetails>.Failure(UserErrors.InvalidRoles);
                }

                // An open shift ties the user to the branch it was opened in.
                if (resolved != user.BranchId && await HasOpenShiftAsync(id, cancellationToken))
                {
                    return Result<UserDetails>.Failure(UserErrors.HasOpenShift);
                }

                branchId = resolved;
                newRoles = found;
            }

            if (await IsEmailTakenAsync(request.Email, id, cancellationToken))
            {
                return Result<UserDetails>.Failure(UserErrors.EmailTaken);
            }

            user.FullName = request.FullName.Trim();
            user.Email = request.Email;
            user.PhoneNumber = request.PhoneNumber;
            user.BranchId = branchId;

            var after = UserSnapshot.Of(user, newRoles.Select(role => role.Name));

            if (!after.Matches(before))
            {
                ReplaceRoles(id, links, newRoles);
                Record(ActivityActions.UserUpdated, id, before, after);
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
        }

        return await _reader.GetAsync(id, cancellationToken);
    }

    /// <summary>Lets a deactivated user sign in again. Activating an active user does nothing.</summary>
    public async Task<Result> ActivateAsync(int id, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var user = await LockUserAsync(id, cancellationToken);
        var error = CheckStaff(user);

        if (error is not null)
        {
            return Result.Failure(error);
        }

        if (!user!.IsActive)
        {
            user.IsActive = true;
            Record(ActivityActions.UserActivated, id, new { IsActive = false }, new { IsActive = true });
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result.Success();
    }

    /// <summary>Stops a user at once and ends all of their sessions.</summary>
    public async Task<Result> DeactivateAsync(int id, CancellationToken cancellationToken = default)
    {
        if (_currentUser.UserId == id)
        {
            return Result.Failure(UserErrors.CannotDeactivateSelf);
        }

        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var user = await LockUserAsync(id, cancellationToken);
        var error = CheckStaff(user);

        if (error is not null)
        {
            return Result.Failure(error);
        }

        if (user!.IsActive)
        {
            if (await HasOpenShiftAsync(id, cancellationToken))
            {
                return Result.Failure(UserErrors.HasOpenShift);
            }

            user.IsActive = false;
            await RevokeAllSessionsAsync(id, cancellationToken);
            Record(ActivityActions.UserDeactivated, id, new { IsActive = true }, new { IsActive = false });
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result.Success();
    }

    /// <summary>
    /// Replaces the password with a temporary one, ends a lock and ends all sessions.
    /// It does not activate a deactivated user.
    /// </summary>
    public async Task<Result<PasswordResetResult>> ResetPasswordAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var user = await LockUserAsync(id, cancellationToken);
        var error = CheckStaff(user);

        if (error is not null)
        {
            return Result<PasswordResetResult>.Failure(error);
        }

        var temporaryPassword = _temporaryPasswords.Create(user!.UserName);
        user.PasswordHash = _passwordHasher.Hash(temporaryPassword);
        user.MustChangePassword = true;
        user.Unlock();
        await RevokeAllSessionsAsync(id, cancellationToken);
        Record(ActivityActions.UserPasswordReset, id, oldValues: null, newValues: null);
        await _context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Result<PasswordResetResult>.Success(new PasswordResetResult(temporaryPassword));
    }

    /// <summary>Replaces the permissions allowed or denied directly to a staff member.</summary>
    public async Task<Result<UserDetails>> SetPermissionsAsync(
        int id,
        SetUserPermissionsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            var user = await LockUserAsync(id, cancellationToken);
            var error = CheckStaff(user);

            if (error is not null)
            {
                return Result<UserDetails>.Failure(error);
            }

            var catalog = await _context.Permissions.ToListAsync(cancellationToken);
            var (wanted, invalid) = ReadOverrides(request, user!.UserType, catalog);

            if (invalid is not null)
            {
                return Result<UserDetails>.Failure(invalid);
            }

            var links = await _context.UserPermissions
                .Where(link => link.UserId == id)
                .ToListAsync(cancellationToken);
            var before = Describe(links.ToDictionary(link => link.PermissionId, link => link.Effect), catalog);
            var after = Describe(wanted, catalog);

            if (!before.SequenceEqual(after))
            {
                ReplaceOverrides(id, links, wanted);
                Record(
                    ActivityActions.UserPermissionsChanged,
                    id,
                    new { Permissions = before },
                    new { Permissions = after });
                await _context.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
        }

        return await _reader.GetAsync(id, cancellationToken);
    }

    // The owner account cannot be stopped, reset or limited through the API.
    private static Error? CheckStaff(User? user) => user switch
    {
        null => UserErrors.NotFound,
        { UserType: UserType.Owner } => UserErrors.OwnerProtected,
        _ => null,
    };

    private static (Dictionary<int, PermissionEffect> Overrides, Error? Error) ReadOverrides(
        SetUserPermissionsRequest request,
        UserType userType,
        IReadOnlyList<Permission> catalog)
    {
        var scope = ScopeOf(userType);
        var byCode = catalog.ToDictionary(permission => permission.Code, StringComparer.Ordinal);
        var overrides = new Dictionary<int, PermissionEffect>();

        foreach (var item in request.Permissions ?? [])
        {
            if (item?.Effect is not PermissionEffect effect
                || !Enum.IsDefined(effect)
                || !byCode.TryGetValue(item.Code, out var permission))
            {
                return (overrides, UserErrors.InvalidPermission);
            }

            if (permission.IsOwnerOnly)
            {
                return (overrides, UserErrors.OwnerOnlyPermission);
            }

            if (permission.Scope != scope)
            {
                return (overrides, UserErrors.InvalidPermission);
            }

            if (!overrides.TryAdd(permission.Id, effect))
            {
                return (overrides, UserErrors.RepeatedPermission);
            }
        }

        return (overrides, null);
    }

    private static List<UserPermissionItem> Describe(
        Dictionary<int, PermissionEffect> overrides,
        IReadOnlyList<Permission> catalog) =>
        catalog
            .Where(permission => overrides.ContainsKey(permission.Id))
            .OrderBy(permission => permission.Code, StringComparer.Ordinal)
            .Select(permission => new UserPermissionItem(permission.Code, overrides[permission.Id]))
            .ToList();

    private static PermissionScope ScopeOf(UserType userType) =>
        userType == UserType.WebStaff ? PermissionScope.Web : PermissionScope.Desktop;

    // Rows that stay are updated in place, because a removed key cannot be added in the same save.
    private void ReplaceOverrides(
        int userId,
        IReadOnlyList<UserPermission> links,
        Dictionary<int, PermissionEffect> wanted)
    {
        foreach (var link in links)
        {
            if (wanted.TryGetValue(link.PermissionId, out var effect))
            {
                link.Effect = effect;
            }
            else
            {
                _context.UserPermissions.Remove(link);
            }
        }

        foreach (var (permissionId, effect) in wanted)
        {
            if (links.All(link => link.PermissionId != permissionId))
            {
                _context.UserPermissions.Add(
                    new UserPermission { UserId = userId, PermissionId = permissionId, Effect = effect });
            }
        }
    }

    private void ReplaceRoles(int userId, IReadOnlyList<UserRole> links, IReadOnlyList<Role> wanted)
    {
        foreach (var link in links.Where(link => wanted.All(role => role.Id != link.RoleId)))
        {
            _context.UserRoles.Remove(link);
        }

        foreach (var role in wanted.Where(role => links.All(link => link.RoleId != role.Id)))
        {
            _context.UserRoles.Add(new UserRole { UserId = userId, RoleId = role.Id });
        }
    }

    // Returns null when a role is unknown, belongs to the other application or is the owner's.
    private async Task<List<Role>?> FindRolesAsync(
        UserType userType,
        IReadOnlyList<int> roleIds,
        CancellationToken cancellationToken)
    {
        var scope = ScopeOf(userType);
        var ids = roleIds.Distinct().ToList();
        var roles = await _context.Roles
            .Where(role => ids.Contains(role.Id))
            .ToListAsync(cancellationToken);
        var isValid = roles.Count == ids.Count
            && roles.All(role => role.Scope == scope && role.Name != SystemRoles.Owner);

        return isValid ? roles : null;
    }

    private async Task<(int? BranchId, Error? Error)> ResolveBranchAsync(
        UserType userType,
        int? requestedBranchId,
        int? currentBranchId,
        CancellationToken cancellationToken)
    {
        if (userType == UserType.WebStaff)
        {
            return (null, requestedBranchId is null ? null : UserErrors.BranchNotAllowed);
        }

        if (requestedBranchId is not int branchId)
        {
            var mainBranchId = await _context.Branches
                .Where(branch => branch.IsMain)
                .Select(branch => branch.Id)
                .SingleAsync(cancellationToken);

            return (mainBranchId, null);
        }

        // A user may stay in a branch that was deactivated, but cannot be moved into one.
        var isAvailable = branchId == currentBranchId
            || await _context.Branches.AnyAsync(
                branch => branch.Id == branchId && branch.IsActive,
                cancellationToken);

        return (branchId, isAvailable ? null : UserErrors.BranchUnavailable);
    }

    private Task<bool> IsEmailTakenAsync(
        string? email,
        int? exceptUserId,
        CancellationToken cancellationToken) =>
        email is null
            ? Task.FromResult(false)
            : _context.Users.AnyAsync(
                user => user.Email == email && user.Id != exceptUserId,
                cancellationToken);

    // The owner has no branch, so the filter is set aside to see the shift wherever it is.
    private Task<bool> HasOpenShiftAsync(int userId, CancellationToken cancellationToken) =>
        _context.Shifts
            .IgnoreQueryFilters()
            .AnyAsync(
                shift => shift.CashierId == userId && shift.Status == ShiftStatus.Open,
                cancellationToken);

    private async Task<User?> LockUserAsync(int userId, CancellationToken cancellationToken)
    {
        await _userLock.AcquireAsync(userId, cancellationToken);

        // Read after the lock, so the values are the latest ones.
        return await _context.Users.SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
    }

    private async Task RevokeAllSessionsAsync(int userId, CancellationToken cancellationToken)
    {
        var now = _clock.UtcNow;
        var sessions = await _context.RefreshTokens
            .Where(token => token.UserId == userId && token.RevokedAtUtc == null)
            .ToListAsync(cancellationToken);

        foreach (var session in sessions)
        {
            session.Revoke(now);
        }
    }

    private void Record(string action, int userId, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.User,
            userId.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}
