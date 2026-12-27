using Elmahata.API.Errors;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Security;

// Defense in depth for the cookie-bearing authentication and store routes.
// CORS alone controls reading a response, not whether a request reaches its action.
internal sealed class BrowserMutationOrigin(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, IOptions<CorsSettings> cors)
    {
        var request = context.Request;
        if ((request.Path.StartsWithSegments("/api/v1/auth") ||
             request.Path.StartsWithSegments("/api/v1/store")) &&
            !HttpMethods.IsGet(request.Method) && !HttpMethods.IsHead(request.Method) &&
            !HttpMethods.IsOptions(request.Method))
        {
            context.Response.Headers.Append("Vary", "Origin, Sec-Fetch-Site");
            var origin = request.Headers.Origin;
            var site = request.Headers["Sec-Fetch-Site"];
            var ownOrigin = $"{request.Scheme}://{request.Host}";
            var allowed = origin.Count == 1 &&
                (string.Equals(origin[0], ownOrigin, StringComparison.OrdinalIgnoreCase) ||
                 cors.Value.AllowedOrigins.Contains(origin[0]!, StringComparer.OrdinalIgnoreCase));

            // Non-browser clients do not send either header and retain their existing
            // authentication contract. Untrusted browser origins cannot use that exception.
            if (origin.Count != 0 ? !allowed :
                site.Count != 0 && (site.Count != 1 ||
                    !string.Equals(site[0], "same-origin", StringComparison.OrdinalIgnoreCase)))
            {
                await ApiProblem.WriteAsync(context, StatusCodes.Status403Forbidden,
                    "browser_origin_forbidden", "The request origin is not allowed.");
                return;
            }
        }

        await next(context);
    }
}
