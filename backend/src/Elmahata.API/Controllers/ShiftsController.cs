using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Shifts;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>The work periods of cashiers, with the count of the cash drawer.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShiftsController : ApiControllerBase
{
    private readonly ShiftService _shifts;
    private readonly ShiftReader _reader;

    public ShiftsController(ShiftService shifts, ShiftReader reader)
    {
        _shifts = shifts;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Shifts.View")]
    public async Task<ActionResult<PagedResult<ShiftListItem>>> List(
        [FromQuery] ShiftListQuery query,
        CancellationToken cancellationToken) =>
        await _reader.ListAsync(query, cancellationToken);

    [HttpGet("{id:long}")]
    [HasPermission("Shifts.View")]
    public async Task<ActionResult<ShiftDetails>> Get(long id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("current")]
    [HasPermission("Shifts.Open")]
    public async Task<ActionResult<ShiftDetails>> Current(CancellationToken cancellationToken)
    {
        var result = await _reader.GetCurrentAsync(cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost("open")]
    [HasPermission("Shifts.Open")]
    public async Task<ActionResult<ShiftDetails>> Open(
        OpenShiftRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _shifts.OpenAsync(request, cancellationToken);

        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        return CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value);
    }

    [HttpPost("{id:long}/close")]
    [HasPermission("Shifts.Close")]
    public async Task<ActionResult<ShiftDetails>> Close(
        long id,
        CloseShiftRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _shifts.CloseAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
