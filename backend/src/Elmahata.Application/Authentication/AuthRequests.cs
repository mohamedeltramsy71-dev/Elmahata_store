using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;

namespace Elmahata.Application.Authentication;

// Classes, not records, so a request is never printed with its password.
public sealed class LoginRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(50, ErrorMessage = ValidationMessages.MaxLength)]
    public string UserName { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(PasswordPolicy.MaxLength, ErrorMessage = ValidationMessages.MaxLength)]
    public string Password { get; init; } = string.Empty;

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? DeviceName { get; init; }
}

/// <summary>Used by the cashier application. The website sends the token in a cookie.</summary>
public sealed class RefreshTokenRequest
{
    [MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string? RefreshToken { get; init; }
}

public sealed class ChangePasswordRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(PasswordPolicy.MaxLength, ErrorMessage = ValidationMessages.MaxLength)]
    public string CurrentPassword { get; init; } = string.Empty;

    /// <summary>Checked by the password policy, which names every broken rule.</summary>
    [Required(ErrorMessage = ValidationMessages.Required)]
    public string NewPassword { get; init; } = string.Empty;

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? DeviceName { get; init; }
}
