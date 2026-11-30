using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.IntegrationTests.Support;

/// <summary>Endpoints that show which time the server received.</summary>
[ApiController]
[Route("test/dates")]
[AllowAnonymous]
public sealed class DateProbeController : ControllerBase
{
    // Midnight in Cairo in winter.
    private static readonly DateTime Midnight = new(2026, 1, 5, 22, 0, 0, DateTimeKind.Utc);

    [HttpGet("filter")]
    public ActionResult<DateTime[]> Filter([FromQuery] DateFilter filter)
    {
        DateTime[] moments = [Midnight.AddSeconds(-1), Midnight, Midnight.AddSeconds(1)];

        return moments
            .Where(moment => filter.From is null || moment >= filter.From)
            .Where(moment => filter.To is null || moment < filter.To)
            .ToArray();
    }

    [HttpGet("query")]
    public DateAnswer Query([FromQuery] DateTime at) => new(at, at.Kind.ToString());

    [HttpPost("body")]
    public DateAnswer Body(DateBody body) => new(body.At, body.At.Kind.ToString());

    // A time as the database returns it, without a kind.
    [HttpGet("stored")]
    public DateAnswer Stored()
    {
        var stored = new DateTime(2026, 1, 5, 10, 30, 0, DateTimeKind.Unspecified);

        return new DateAnswer(stored, stored.Kind.ToString());
    }
}

public sealed class DateFilter
{
    public DateTime? From { get; set; }

    public DateTime? To { get; set; }
}

public sealed record DateBody(DateTime At);

public sealed record DateAnswer(DateTime At, string Kind);
