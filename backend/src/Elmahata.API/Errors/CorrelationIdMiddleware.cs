using System.Text.RegularExpressions;

namespace Elmahata.API.Errors;

/// <summary>
/// Gives every request an id that is returned to the client, so a reported failure can be
/// found in the logs. A client may choose the id, which it then knows even without a response.
/// </summary>
internal sealed partial class CorrelationIdMiddleware
{
    public const string HeaderName = "X-Correlation-Id";

    private readonly RequestDelegate _next;
    private readonly ILogger<CorrelationIdMiddleware> _logger;

    public CorrelationIdMiddleware(RequestDelegate next, ILogger<CorrelationIdMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var received = context.Request.Headers[HeaderName].ToString();
        var id = Acceptable().IsMatch(received) ? received : Guid.NewGuid().ToString("N");
        context.TraceIdentifier = id;

        // Added when the response starts, because handling an exception clears the headers.
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[HeaderName] = id;

            return Task.CompletedTask;
        });

        // Every log entry written during the request carries the id.
        using var scope = _logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = id });

        await _next(context);
    }

    // Nothing that could forge a log line or fill the logs.
    [GeneratedRegex(@"\A[A-Za-z0-9-]{1,64}\z")]
    private static partial Regex Acceptable();
}
