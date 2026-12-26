using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.WebStore;

public sealed class CustomerSignupRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), EmailAddress(ErrorMessage = ValidationMessages.Email), MaxLength(256, ErrorMessage = ValidationMessages.MaxLength)]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(40, ErrorMessage = ValidationMessages.MaxLength)]
    public string Phone { get; init; } = string.Empty;
}

public sealed class CustomerRegistration
{
    [Required(ErrorMessage = ValidationMessages.Required), EmailAddress(ErrorMessage = ValidationMessages.Email), MaxLength(256, ErrorMessage = ValidationMessages.MaxLength)]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(128, ErrorMessage = ValidationMessages.MaxLength)]
    public string EmailProof { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(128, ErrorMessage = ValidationMessages.MaxLength)]
    public string PhoneProof { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public string FullName { get; init; } = string.Empty;

    [MaxLength(128, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Password { get; init; }

    [MaxLength(8192, ErrorMessage = ValidationMessages.MaxLength)]
    public string? GoogleToken { get; init; }
}

public sealed class CustomerLogin
{
    [Required(ErrorMessage = ValidationMessages.Required), EmailAddress(ErrorMessage = ValidationMessages.Email), MaxLength(256, ErrorMessage = ValidationMessages.MaxLength)]
    public string Email { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(128, ErrorMessage = ValidationMessages.MaxLength)]
    public string Password { get; init; } = string.Empty;
}

public sealed class GoogleLogin
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(8192, ErrorMessage = ValidationMessages.MaxLength)]
    public string Token { get; init; } = string.Empty;
}

public sealed class CustomerForgotPassword
{
    [Required(ErrorMessage = ValidationMessages.Required), EmailAddress(ErrorMessage = ValidationMessages.Email), MaxLength(256, ErrorMessage = ValidationMessages.MaxLength)]
    public string Email { get; init; } = string.Empty;
}

public sealed class CustomerResetPassword
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(128, ErrorMessage = ValidationMessages.MaxLength)]
    public string Token { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(128, ErrorMessage = ValidationMessages.MaxLength)]
    public string Password { get; init; } = string.Empty;
}

public sealed record CustomerSession(string AccessToken, DateTime AccessExpiresAtUtc, string RefreshToken,
    DateTime RefreshExpiresAtUtc);

public sealed record CustomerGoogleIdentity(string Subject, string Email);

public interface ICustomerGoogleVerifier
{
    Task<CustomerGoogleIdentity?> VerifyAsync(string token, CancellationToken cancellationToken);
}

public interface ICustomerProofDelivery
{
    Task SendEmailAsync(string email, string purpose, string token, CancellationToken cancellationToken);
    Task SendPhoneAsync(string phone, string token, CancellationToken cancellationToken);
    Task SendOrderCodeAsync(string phone, string token, CancellationToken cancellationToken) =>
        SendPhoneAsync(phone, token, cancellationToken);
}

public sealed class CustomerProofUnavailableException : Exception
{
    public CustomerProofUnavailableException() : base("Customer verification delivery is unavailable.") { }
}
