using System.ComponentModel.DataAnnotations;
using Elmahata.API.Idempotency;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.IntegrationTests.Support;

/// <summary>Operations that save a row, so that a test can count how often they ran.</summary>
[ApiController]
[Route("test/idempotency")]
public sealed class IdempotencyProbeController : ControllerBase
{
    public const string RefuseHeader = "X-Test-Refuse";
    public const string CrashHeader = "X-Test-Crash";

    private readonly IAppDbContext _context;

    public IdempotencyProbeController(IAppDbContext context)
    {
        _context = context;
    }

    [HttpPost("roles")]
    [Idempotent]
    public async Task<ActionResult<RoleAnswer>> Add(RoleBody body, CancellationToken cancellationToken)
    {
        var role = await SaveAsync(body, cancellationToken);

        // Both failures come after saving, so that a test sees whether the row is undone.
        if (Request.Headers.ContainsKey(RefuseHeader))
        {
            return Conflict();
        }

        if (Request.Headers.ContainsKey(CrashHeader))
        {
            throw new InvalidOperationException("The test asked for a failure.");
        }

        return StatusCode(StatusCodes.Status201Created, new RoleAnswer(role.Id, role.Name));
    }

    [HttpPost("roles/quiet")]
    [Idempotent]
    public async Task<IActionResult> AddQuietly(RoleBody body, CancellationToken cancellationToken)
    {
        await SaveAsync(body, cancellationToken);

        return NoContent();
    }

    private async Task<Role> SaveAsync(RoleBody body, CancellationToken cancellationToken)
    {
        var role = new Role { Name = body.Name!, Scope = PermissionScope.Desktop };
        _context.Roles.Add(role);
        await _context.SaveChangesAsync(cancellationToken);

        return role;
    }
}

public sealed class RoleBody
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public string? Name { get; set; }
}

public sealed record RoleAnswer(int Id, string Name);
