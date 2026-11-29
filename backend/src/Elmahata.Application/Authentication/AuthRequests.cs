using System.ComponentModel.DataAnnotations;
using Elmahata.Domain.Identity;

namespace Elmahata.Application.Authentication;

// Classes, not records, so a request is never printed with its password.
public sealed class LoginRequest
{
    [Required]
    [MaxLength(50)]
    public string UserName { get; init; } = string.Empty;

    [Required]
    [MaxLength(PasswordPolicy.MaxLength)]
    public string Password { get; init; } = string.Empty;

    [MaxLength(100)]
    public string? DeviceName { get; init; }
}

/// <summary>Used by the cashier application. The website sends the token in a cookie.</summary>
public sealed class RefreshTokenRequest
{
    [MaxLength(200)]
    public string? RefreshToken { get; init; }
}

public sealed class ChangePasswordRequest
{
    [Required]
    [MaxLength(PasswordPolicy.MaxLength)]
    public string CurrentPassword { get; init; } = string.Empty;

    /// <summary>Checked by the password policy, which names every broken rule.</summary>
    [Required]
    public string NewPassword { get; init; } = string.Empty;

    [MaxLength(100)]
    public string? DeviceName { get; init; }
}
