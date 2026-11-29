using Microsoft.Extensions.Options;

namespace Elmahata.Infrastructure.Security;

/// <summary>Stops the application from starting with unsafe token settings.</summary>
public sealed class JwtSettingsValidator : IValidateOptions<JwtSettings>
{
    public ValidateOptionsResult Validate(string? name, JwtSettings options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var errors = new List<string>();

        // The key itself is never part of a message.
        if (string.IsNullOrWhiteSpace(options.SigningKey)
            || options.SigningKey.Length < JwtSettings.MinSigningKeyLength)
        {
            errors.Add($"Jwt:SigningKey must have at least {JwtSettings.MinSigningKeyLength} characters.");
        }

        if (string.IsNullOrWhiteSpace(options.Issuer))
        {
            errors.Add("Jwt:Issuer is required.");
        }

        if (string.IsNullOrWhiteSpace(options.Audience))
        {
            errors.Add("Jwt:Audience is required.");
        }

        if (options.RefreshTokenDays is < 1 or > JwtSettings.MaxRefreshTokenDays)
        {
            errors.Add($"Jwt:RefreshTokenDays must be between 1 and {JwtSettings.MaxRefreshTokenDays}.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}
