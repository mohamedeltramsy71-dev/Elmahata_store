using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Errors;

/// <summary>
/// The one shape of every error: a status, a stable code, a message for the user,
/// the correlation id of the request and, when fields are wrong, their messages.
/// </summary>
internal static class ApiProblem
{
    private const string ContentType = "application/problem+json";
    private const string CodeKey = "code";
    private const string CorrelationIdKey = "correlationId";

    public static ProblemDetails Create(
        int status,
        string code,
        string message,
        IReadOnlyDictionary<string, string[]>? fieldErrors = null)
    {
        var problem = fieldErrors is null
            ? new ProblemDetails()
            : new ValidationProblemDetails(new Dictionary<string, string[]>(fieldErrors));
        problem.Status = status;
        problem.Title = message;
        problem.Extensions[CodeKey] = code;

        return problem;
    }

    public static void AddCorrelationId(ProblemDetails problem, HttpContext context) =>
        problem.Extensions[CorrelationIdKey] = context.TraceIdentifier;

    /// <summary>Writes an error from outside the controllers.</summary>
    public static Task WriteAsync(HttpContext context, int status, string code, string message)
    {
        var problem = Create(status, code, message);
        AddCorrelationId(problem, context);
        context.Response.StatusCode = status;

        return context.Response.WriteAsJsonAsync(
            problem,
            problem.GetType(),
            options: null,
            ContentType,
            context.RequestAborted);
    }
}
