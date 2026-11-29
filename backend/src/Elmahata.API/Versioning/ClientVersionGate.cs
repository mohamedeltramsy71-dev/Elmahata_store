using Elmahata.API.Security;
using Elmahata.Application.Common;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Versioning;

/// <summary>
/// Desktop clients are copied from machine to machine, so an old one is stopped here before
/// it can do anything. The website is always the latest version and is not checked.
/// </summary>
internal sealed class ClientVersionGate
{
    public const string HeaderName = "X-Client-Version";
    private const string ApiPath = "/api";
    private const string CodeKey = "code";

    private readonly RequestDelegate _next;
    private readonly Version _minimum;

    public ClientVersionGate(RequestDelegate next, IOptions<ClientVersionSettings> settings)
    {
        _next = next;
        _minimum = ClientVersion.TryParse(settings.Value.MinClientVersion, out var minimum)
            ? minimum
            : throw new InvalidOperationException("The minimum client version is not valid.");
    }

    public Task InvokeAsync(HttpContext context)
    {
        var rejection = IsChecked(context) ? Check(context.Request) : null;

        return rejection is null ? _next(context) : rejection.ExecuteAsync(context);
    }

    private static bool IsChecked(HttpContext context) =>
        context.Request.Path.StartsWithSegments(ApiPath, StringComparison.OrdinalIgnoreCase)
        && context.GetEndpoint()?.Metadata.GetMetadata<AllowAnyClientVersionAttribute>() is null
        && !RefreshCookie.IsWebClient(context.Request);

    private IResult? Check(HttpRequest request)
    {
        var header = request.Headers[HeaderName].ToString();

        if (header.Length == 0)
        {
            return Reject(
                StatusCodes.Status400BadRequest,
                ErrorCodes.ClientVersionRequired,
                "الطلب لا يحدد نسخة البرنامج.");
        }

        if (!ClientVersion.TryParse(header, out var version))
        {
            return Reject(
                StatusCodes.Status400BadRequest,
                ErrorCodes.InvalidClientVersion,
                "نسخة البرنامج مكتوبة بشكل غير صحيح.");
        }

        return version < _minimum
            ? Reject(
                StatusCodes.Status426UpgradeRequired,
                ErrorCodes.ClientUpgradeRequired,
                "هذه النسخة من البرنامج قديمة. حدّث البرنامج ثم حاول مرة أخرى.")
            : null;
    }

    private static IResult Reject(int status, string code, string message) =>
        Results.Problem(
            statusCode: status,
            title: message,
            extensions: new Dictionary<string, object?> { [CodeKey] = code });
}
