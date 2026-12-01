using Elmahata.Domain.Identity;

namespace Elmahata.Application.Users;

/// <summary>A user as shown in the list.</summary>
public sealed record UserListItem(
    int Id,
    string FullName,
    string UserName,
    UserType UserType,
    int? BranchId,
    bool IsActive,
    DateTime? LastLoginAtUtc);

/// <summary>Everything the owner sees about one user.</summary>
public sealed record UserDetails(
    int Id,
    string FullName,
    string UserName,
    string? Email,
    string? PhoneNumber,
    UserType UserType,
    int? BranchId,
    string? BranchName,
    bool IsActive,
    bool IsLockedOut,
    bool MustChangePassword,
    DateTime? LastLoginAtUtc,
    DateTime CreatedAtUtc,
    IReadOnlyList<UserRoleItem> Roles,
    IReadOnlyList<UserPermissionItem> Permissions);

public sealed record UserRoleItem(int Id, string Name);

/// <summary>A permission set directly on the user, on top of the roles.</summary>
public sealed record UserPermissionItem(string Code, PermissionEffect Effect);

// Classes, not records, so a temporary password is never printed by accident.

/// <summary>A new user. The temporary password is not shown again.</summary>
public sealed class CreatedUser
{
    public CreatedUser(UserDetails user, string temporaryPassword)
    {
        User = user;
        TemporaryPassword = temporaryPassword;
    }

    public UserDetails User { get; }

    public string TemporaryPassword { get; }
}

/// <summary>The password that replaced the old one. It is not shown again.</summary>
public sealed class PasswordResetResult
{
    public PasswordResetResult(string temporaryPassword)
    {
        TemporaryPassword = temporaryPassword;
    }

    public string TemporaryPassword { get; }
}
