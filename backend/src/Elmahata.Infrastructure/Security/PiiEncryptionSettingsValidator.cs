using Microsoft.Extensions.Options;

namespace Elmahata.Infrastructure.Security;

/// <summary>Stops the application from starting without a strong PII encryption key.</summary>
public sealed class PiiEncryptionSettingsValidator : IValidateOptions<PiiEncryptionSettings>
{
    public ValidateOptionsResult Validate(string? name, PiiEncryptionSettings options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.PiiEncryptionKey)
            || options.PiiEncryptionKey.Length < PiiEncryptionSettings.MinKeyLength)
        {
            return ValidateOptionsResult.Fail(
                $"Security:PiiEncryptionKey must have at least {PiiEncryptionSettings.MinKeyLength} characters.");
        }

        return ValidateOptionsResult.Success;
    }
}
