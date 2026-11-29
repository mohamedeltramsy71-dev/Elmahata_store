using System.Diagnostics;
using Elmahata.API.Security;

namespace Elmahata.API.Logging;

/// <summary>
/// Writes one entry for every request. Only what is listed here is written: never a query
/// string, a header or a body.
/// </summary>
internal sealed partial class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var started = Stopwatch.GetTimestamp();

        await _next(context);

        var status = context.Response.StatusCode;
        LogRequest(
            _logger,
            status >= StatusCodes.Status500InternalServerError ? LogLevel.Error : LogLevel.Information,
            context.Request.Method,
            // Encoded, so a path cannot start a new line in the console.
            context.Request.Path.ToUriComponent(),
            status,
            (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds,
            context.User.GetUserId(),
            context.Connection.RemoteIpAddress?.ToString());
    }

    [LoggerMessage(Message = "{Method} {Path} => {StatusCode} in {ElapsedMs} ms (user {UserId}, ip {ClientIp})")]
    private static partial void LogRequest(
        ILogger logger,
        LogLevel level,
        string method,
        string path,
        int statusCode,
        long elapsedMs,
        int? userId,
        string? clientIp);
}
