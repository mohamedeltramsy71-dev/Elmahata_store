using Elmahata.API.Documentation;

namespace Elmahata.API.Security;

/// <summary>Tells a browser to treat every response as data and nothing else.</summary>
internal sealed class SecurityHeadersMiddleware
{
    private readonly RequestDelegate _next;
    private readonly bool _isDevelopment;

    public SecurityHeadersMiddleware(RequestDelegate next, IHostEnvironment environment)
    {
        _next = next;
        _isDevelopment = environment.IsDevelopment();
    }

    public Task InvokeAsync(HttpContext context)
    {
        // The documentation page needs its scripts and styles, and exists only in development.
        var isDocumentation = _isDevelopment && context.Request.Path.StartsWithSegments(
            ApiDocumentationRegistration.PathPrefix,
            StringComparison.OrdinalIgnoreCase);

        // Preserve the native HSTS policy (including its host exclusions) when an
        // exception handler clears headers. Never synthesize HSTS for HTTP.
        var hsts = context.Response.Headers.StrictTransportSecurity;
        // Added when the response starts, because handling an exception clears the headers.
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";
            if (context.Request.IsHttps && !Microsoft.Extensions.Primitives.StringValues.IsNullOrEmpty(hsts))
            {
                headers.StrictTransportSecurity = hsts;
            }

            if (!isDocumentation)
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            }

            return Task.CompletedTask;
        });

        return _next(context);
    }
}
