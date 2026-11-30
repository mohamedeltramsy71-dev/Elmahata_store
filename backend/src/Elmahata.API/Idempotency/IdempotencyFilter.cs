using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Elmahata.API.Errors;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Idempotency;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.Options;

namespace Elmahata.API.Idempotency;

// A new instance serves every request, so what is read first is kept for the action.
internal sealed class IdempotencyFilter : IAsyncResourceFilter, IAsyncActionFilter
{
    public const string HeaderName = "Idempotency-Key";

    private const int MaxKeyLength = 100;
    private const string JsonContentType = "application/json; charset=utf-8";

    private readonly IdempotencyService _service;
    private readonly ICurrentUser _currentUser;
    private readonly JsonSerializerOptions _json;

    private string _key = string.Empty;
    private string _requestHash = string.Empty;

    public IdempotencyFilter(
        IdempotencyService service,
        ICurrentUser currentUser,
        IOptions<JsonOptions> json)
    {
        _service = service;
        _currentUser = currentUser;
        _json = json.Value.JsonSerializerOptions;
    }

    public async Task OnResourceExecutionAsync(
        ResourceExecutingContext context,
        ResourceExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        var header = request.Headers[HeaderName];

        if (header.Count == 0)
        {
            context.Result = Problem(
                StatusCodes.Status400BadRequest,
                ErrorCodes.IdempotencyKeyRequired,
                "الطلب لا يحمل مفتاح منع التكرار.");
            return;
        }

        var key = header.ToString();

        if (header.Count > 1 || !IsUsable(key))
        {
            context.Result = Problem(
                StatusCodes.Status400BadRequest,
                ErrorCodes.InvalidIdempotencyKey,
                "مفتاح منع التكرار مكتوب بشكل غير صحيح.");
            return;
        }

        _key = key;

        // Read before the model binding, which consumes the body.
        _requestHash = await HashAsync(request, context.HttpContext.RequestAborted);

        await next();
    }

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var httpContext = context.HttpContext;
        var userId = _currentUser.UserId
            ?? throw new InvalidOperationException("An idempotent action needs a signed in user.");
        var request = new IdempotentRequest(
            userId,
            _key,
            httpContext.Request.Method,
            httpContext.Request.Path.Value ?? string.Empty,
            _requestHash);

        var outcome = await _service.ExecuteAsync(
            request,
            async () => Capture(await next()),
            httpContext.RequestAborted);

        if (outcome.Previous is { } previous)
        {
            context.Result = Repeat(previous);
        }
        else if (outcome.Decision == IdempotencyDecision.KeyReused)
        {
            context.Result = Problem(
                StatusCodes.Status422UnprocessableEntity,
                ErrorCodes.IdempotencyKeyReused,
                "مفتاح منع التكرار استُخدم من قبل مع طلب مختلف.");
        }
    }

    // Visible characters without spaces, as in a GUID.
    private static bool IsUsable(string key) =>
        key.Length is > 0 and <= MaxKeyLength && key.All(character => character is > ' ' and <= '~');

    // The query is part of the request, so it counts as much as the body.
    private static async Task<string> HashAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        request.EnableBuffering();

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(request.QueryString.Value + "\n"));

        var buffer = new byte[4096];
        int read;

        while ((read = await request.Body.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
        }

        request.Body.Position = 0;

        return Convert.ToHexString(hash.GetHashAndReset());
    }

    // Null for a failure, so that nothing is kept and the client may try again.
    private StoredResponse? Capture(ActionExecutedContext executed)
    {
        if (executed.Canceled || (executed.Exception is not null && !executed.ExceptionHandled))
        {
            return null;
        }

        return executed.Result switch
        {
            ObjectResult result when IsSuccess(result.StatusCode ?? StatusCodes.Status200OK) =>
                new StoredResponse(result.StatusCode ?? StatusCodes.Status200OK, Serialize(result.Value)),
            StatusCodeResult result when IsSuccess(result.StatusCode) =>
                new StoredResponse(result.StatusCode, Body: null),
            IStatusCodeActionResult { StatusCode: >= StatusCodes.Status300MultipleChoices } => null,
            _ => throw new InvalidOperationException("An idempotent action returns a value or a status."),
        };
    }

    private string? Serialize(object? value) =>
        value is null ? null : JsonSerializer.Serialize(value, value.GetType(), _json);

    private static bool IsSuccess(int status) =>
        status is >= StatusCodes.Status200OK and < StatusCodes.Status300MultipleChoices;

    private static IActionResult Repeat(StoredResponse response) => response.Body is null
        ? new StatusCodeResult(response.StatusCode)
        : new ContentResult
        {
            StatusCode = response.StatusCode,
            Content = response.Body,
            ContentType = JsonContentType,
        };

    private static ProblemResult Problem(int status, string code, string message) =>
        new(ApiProblem.Create(status, code, message));
}
