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

        // Added when the response starts, because handling an exception clears the headers.
        context.Response.OnStarting(() =>
        {
            var headers = context.Response.Headers;
            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";

            if (!isDocumentation)
            {
                headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
            }

            return Task.CompletedTask;
        });

        return _next(context);
    }
}
