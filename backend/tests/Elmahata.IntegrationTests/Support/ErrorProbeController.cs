using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.IntegrationTests.Support;

/// <summary>One endpoint for every way a request can fail inside the server.</summary>
[ApiController]
[Route("test/errors")]
[AllowAnonymous]
public sealed class ErrorProbeController : ControllerBase
{
    public const string InternalDetail = "internal detail that must not leave the server";

    [HttpGet("crash")]
    public IActionResult Crash() => throw new InvalidOperationException(InternalDetail);

    [HttpGet("concurrency")]
    public IActionResult Concurrency() => throw new DbUpdateConcurrencyException(InternalDetail);

    [HttpGet("forbidden")]
    public IActionResult Refused() => Forbid();

    [HttpGet("missing")]
    public IActionResult Missing() => NotFound();
}
