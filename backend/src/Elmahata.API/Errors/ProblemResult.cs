using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Errors;

/// <summary>An error returned by a controller.</summary>
internal sealed class ProblemResult : ObjectResult
{
    private readonly ProblemDetails _problem;

    public ProblemResult(ProblemDetails problem)
        : base(problem)
    {
        _problem = problem;
        StatusCode = problem.Status;
    }

    public override void OnFormatting(ActionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        ApiProblem.AddCorrelationId(_problem, context.HttpContext);
        base.OnFormatting(context);
    }
}
