using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Common;

/// <summary>Turns an expected failure into an HTTP response.</summary>
internal static class ErrorResponses
{
    private const string CodeKey = "code";

    public static ObjectResult ToResponse(this Error error)
    {
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            ErrorType.Locked => StatusCodes.Status423Locked,
            _ => throw new InvalidOperationException($"The error type '{error.Type}' has no status code."),
        };

        var problem = error.FieldErrors is null
            ? new ProblemDetails()
            : new ValidationProblemDetails(new Dictionary<string, string[]>(error.FieldErrors));
        problem.Status = status;
        problem.Title = error.Message;
        problem.Extensions[CodeKey] = error.Code;

        return new ObjectResult(problem) { StatusCode = status };
    }
}
