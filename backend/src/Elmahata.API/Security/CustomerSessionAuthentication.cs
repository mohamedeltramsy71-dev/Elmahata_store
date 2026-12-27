using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Security;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class CustomerSessionRequiredAttribute : AuthorizeAttribute
{
    public CustomerSessionRequiredAttribute() => Policy = CustomerSessionAuthentication.SchemeName;
}

internal sealed class CustomerSessionAuthentication(IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger, UrlEncoder encoder, CustomerSessions sessions)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    public const string SchemeName = "StoreCustomer";
    private const string AccountClaim = "customer_account_id";

    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!AuthenticationHeaderValue.TryParse(Request.Headers.Authorization, out var value) ||
            !string.Equals(value.Scheme, "Bearer", StringComparison.OrdinalIgnoreCase) ||
            value.Parameter is not { Length: > 0 and <= 128 } secret)
        {
            return AuthenticateResult.NoResult();
        }

        var accountId = await sessions.ResolveAsync(secret, Context.RequestAborted);
        if (accountId is not int id)
        {
            return AuthenticateResult.Fail("Invalid store customer session.");
        }

        var principal = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(AccountClaim, id.ToString(System.Globalization.CultureInfo.InvariantCulture))], SchemeName));
        return AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName));
    }

    internal static int AccountId(ClaimsPrincipal principal)
    {
        var identities = principal.Identities.Where(identity =>
            identity.IsAuthenticated && identity.AuthenticationType == SchemeName).ToArray();
        if (identities.Length == 1 && identities[0].FindAll(AccountClaim).Count() == 1 &&
            int.TryParse(identities[0].FindFirst(AccountClaim)?.Value, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var id) && id > 0)
        {
            return id;
        }

        throw new InvalidOperationException("Missing customer session identity.");
    }
}
