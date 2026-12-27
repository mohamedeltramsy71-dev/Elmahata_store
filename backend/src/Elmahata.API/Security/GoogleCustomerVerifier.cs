using Elmahata.Application.WebStore;
using Elmahata.Infrastructure.Security;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Elmahata.API.Security;

internal sealed class GoogleCustomerVerifier(IConfiguration settings, IHttpClientFactory clients) : ICustomerGoogleVerifier
{
    private readonly ConfigurationManager<OpenIdConnectConfiguration> _metadata = new(
        GoogleMetadataRetriever.MetadataAddress, new OpenIdConnectConfigurationRetriever(),
        new GoogleMetadataRetriever(clients.CreateClient("GoogleIdentityMetadata")));

    public async Task<CustomerGoogleIdentity?> VerifyAsync(string token, CancellationToken cancellationToken)
    {
        var clientId = settings["WebGoogle:ClientId"];
        if (!StartupConfigurationPolicy.IsValidGoogleClientId(clientId) || token is not { Length: > 0 and <= 8192 })
        {
            return null;
        }

        OpenIdConnectConfiguration configuration;
        try
        {
            configuration = await _metadata.GetConfigurationAsync(cancellationToken);
        }
        catch (InvalidOperationException) when (!cancellationToken.IsCancellationRequested)
        {
            return null;
        }

        var validator = new JsonWebTokenHandler();
        var result = await validator.ValidateTokenAsync(token, new TokenValidationParameters
        {
            RequireSignedTokens = true,
            RequireExpirationTime = true,
            ValidateLifetime = true,
            ValidateAudience = true,
            ValidIssuers = ["https://accounts.google.com", "accounts.google.com"],
            ValidAudience = clientId,
            ValidAlgorithms = [SecurityAlgorithms.RsaSha256],
            IssuerSigningKeys = configuration.SigningKeys,
            ValidateIssuerSigningKey = true,
            ClockSkew = TimeSpan.FromMinutes(1),
        });

        if (result.Exception is SecurityTokenSignatureKeyNotFoundException)
        {
            _metadata.RequestRefresh();
        }

        if (!result.IsValid || result.ClaimsIdentity is not { } identity ||
            !string.Equals(identity.FindFirst("email_verified")?.Value, "true", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var subject = identity.FindFirst("sub")?.Value;
        var email = identity.FindFirst("email")?.Value;
        return subject is { Length: > 0 and <= 100 } && email is { Length: > 0 and <= 256 }
            ? new CustomerGoogleIdentity(subject, email)
            : null;
    }
}
