using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;

namespace Elmahata.Application.Roles;

/// <summary>The details the owner writes for a role, new or existing.</summary>
public abstract class RoleDetailsRequest
{
    private readonly string? _description;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string Name { get; init; } = string.Empty;

    /// <summary>Blank means no description.</summary>
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Description
    {
        get => _description;
        init => _description = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    /// <summary>The codes of every permission the role gives. At least one.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MinLength(1, ErrorMessage = ValidationMessages.MinItems)]
    public IReadOnlyList<string>? Permissions { get; init; }
}

public sealed class CreateRoleRequest : RoleDetailsRequest
{
    /// <summary>The application the role is for. It cannot be changed later.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    public PermissionScope? Scope { get; init; }
}

/// <summary>Replaces every detail, so a description that is left out is cleared.</summary>
public sealed class UpdateRoleRequest : RoleDetailsRequest
{
}
