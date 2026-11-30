using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;

namespace Elmahata.Application.Users;

/// <summary>The details the owner writes for a staff account, new or existing.</summary>
public abstract class UserDetailsRequest
{
    private readonly string? _email;
    private readonly string? _phoneNumber;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(150, ErrorMessage = ValidationMessages.MaxLength)]
    public string FullName { get; init; } = string.Empty;

    /// <summary>Blank means no email.</summary>
    [EmailAddress(ErrorMessage = ValidationMessages.Email)]
    [MaxLength(256, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Email
    {
        get => _email;
        init => _email = Optional(value);
    }

    /// <summary>Blank means no phone number.</summary>
    [MaxLength(20, ErrorMessage = ValidationMessages.MaxLength)]
    public string? PhoneNumber
    {
        get => _phoneNumber;
        init => _phoneNumber = Optional(value);
    }

    /// <summary>
    /// Only shop staff work in a branch. Without one they are placed in the main branch.
    /// </summary>
    public int? BranchId { get; init; }

    private static string? Optional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

public sealed class CreateUserRequest : UserDetailsRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(50, ErrorMessage = ValidationMessages.MaxLength)]
    public string UserName { get; init; } = string.Empty;

    /// <summary>Shop staff or website staff. It cannot be changed later.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    public UserType? UserType { get; init; }

    /// <summary>No role is given unless it is named here.</summary>
    public IReadOnlyList<int>? RoleIds { get; init; }
}

/// <summary>Replaces every detail, so a value that is left out is cleared.</summary>
public sealed class UpdateUserRequest : UserDetailsRequest
{
    /// <summary>All the roles the user keeps. An empty list removes every role.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<int>? RoleIds { get; init; }
}

/// <summary>Replaces every permission set directly on the user.</summary>
public sealed class SetUserPermissionsRequest
{
    /// <summary>An empty list leaves only what the roles give.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<PermissionOverrideRequest>? Permissions { get; init; }
}

public sealed class PermissionOverrideRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Code { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    public PermissionEffect? Effect { get; init; }
}
