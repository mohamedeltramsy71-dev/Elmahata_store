using System.Globalization;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Elmahata.API.Controllers;
using Elmahata.Application.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Security;

/// <summary>The process-local account budget is independent of client address and session.</summary>
internal sealed class IdentityRequestLimiter(IOptions<RateLimitSettings> settings) : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(
        key => RateLimitPartition.GetFixedWindowLimiter(key, _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = settings.Value.IdentityPerMinute,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
        }));

    public RateLimitLease Acquire(string key) => _limiter.AttemptAcquire(key);
    public void Dispose() => _limiter.Dispose();
}

internal sealed class IdentityRateLimitMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IdentityRequestLimiter limiter)
    {
        var principal = context.User;

        // StoreCartController has optional customer authentication (guests are also
        // supported). Resolve its exact existing scheme before the action; the
        // authentication handler caches the result for OwnerAsync in this request.
        // Do not elevate or replace the request principal or change authorization.
        if (context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>()
                ?.ControllerTypeInfo.AsType() == typeof(StoreCartController)
            && context.Request.Headers.ContainsKey("Authorization"))
        {
            var customer = await context.AuthenticateAsync(CustomerSessionAuthentication.SchemeName);
            if (customer.Succeeded) principal = customer.Principal!;
        }

        var key = AccountKey(principal);
        if (key is not null)
        {
            using var lease = limiter.Acquire(key);
            if (!lease.IsAcquired)
            {
                await NetworkProtectionRegistration.WriteRateLimitRejectionAsync(context, lease);
                return;
            }
        }

        await next(context);
    }

    private static string? AccountKey(ClaimsPrincipal principal)
    {
        if (principal.Identities.Any(identity =>
                identity.IsAuthenticated && identity.AuthenticationType == CustomerSessionAuthentication.SchemeName))
        {
            return "customer:" + CustomerSessionAuthentication.AccountId(principal)
                .ToString(CultureInfo.InvariantCulture);
        }

        // Only a validated staff principal can supply this identifier.
        return principal.Identities.Any(identity => identity.IsAuthenticated)
            && int.TryParse(principal.FindFirst(TokenClaims.UserId)?.Value, NumberStyles.None,
                CultureInfo.InvariantCulture, out var staffId) && staffId > 0
            ? "staff:" + staffId.ToString(CultureInfo.InvariantCulture) : null;
    }
}
