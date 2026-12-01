using System.ComponentModel.DataAnnotations;
using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Terminals;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>The cashier machines. A terminal is deactivated rather than deleted.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TerminalsController : ApiControllerBase
{
    private readonly TerminalService _terminals;
    private readonly TerminalReader _reader;

    public TerminalsController(TerminalService terminals, TerminalReader reader)
    {
        _terminals = terminals;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Terminals.View")]
    public async Task<ActionResult<IReadOnlyList<TerminalDetails>>> List(
        CancellationToken cancellationToken) =>
        Ok(await _reader.ListAsync(cancellationToken));

    [HttpGet("current")]
    [HasPermission("Shifts.Open")]
    public async Task<ActionResult<TerminalDetails>> Current(
        [FromQuery]
        [Required(ErrorMessage = ValidationMessages.Required)]
        [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
        string machineKey,
        CancellationToken cancellationToken)
    {
        var result = await _reader.FindByMachineKeyAsync(machineKey, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Terminals.Manage")]
    public async Task<ActionResult<TerminalDetails>> Create(
        CreateTerminalRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _terminals.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("Terminals.Manage")]
    public async Task<ActionResult<TerminalDetails>> Update(
        int id,
        UpdateTerminalRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _terminals.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
