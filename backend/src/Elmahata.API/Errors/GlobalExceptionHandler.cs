using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Diagnostics;

namespace Elmahata.API.Errors;

/// <summary>
/// Answers every unhandled exception without any detail from inside the server.
/// The exception itself is logged by the exception handling middleware.
/// </summary>
internal sealed class GlobalExceptionHandler : IExceptionHandler
{
    private readonly ISaveConflictDetector _conflicts;

    public GlobalExceptionHandler(ISaveConflictDetector conflicts)
    {
        _conflicts = conflicts;
    }

    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        // The client left, so nobody reads the response.
        if (exception is OperationCanceledException && httpContext.RequestAborted.IsCancellationRequested)
        {
            httpContext.Response.StatusCode = StatusCodes.Status499ClientClosedRequest;

            return true;
        }

        var (status, code, message) = Describe(exception);
        await ApiProblem.WriteAsync(httpContext, status, code, message);

        return true;
    }

    private (int Status, string Code, string Message) Describe(Exception exception)
    {
        if (exception is BadHttpRequestException badRequest)
        {
            return (badRequest.StatusCode, ErrorCodes.BadRequest, "تعذّر قراءة الطلب.");
        }

        return _conflicts.Detect(exception) switch
        {
            SaveConflict.Concurrency => (
                StatusCodes.Status409Conflict,
                ErrorCodes.ConcurrencyConflict,
                "البيانات اتغيرت أثناء الحفظ. حدّث الصفحة وحاول مرة أخرى."),
            SaveConflict.LockConflict => (
                StatusCodes.Status409Conflict,
                ErrorCodes.LockConflict,
                "كان فيه عملية تانية على نفس الصنف في نفس الوقت. حاول مرة أخرى."),
            SaveConflict.DuplicateValue => (
                StatusCodes.Status409Conflict,
                ErrorCodes.DuplicateValue,
                "هذه القيمة مسجلة بالفعل."),
            _ => (
                StatusCodes.Status500InternalServerError,
                ErrorCodes.InternalError,
                "حدث خطأ غير متوقع. حاول مرة أخرى."),
        };
    }
}
