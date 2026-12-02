using System.ComponentModel.DataAnnotations;
using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Printing;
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

    [HttpGet("{id:int}/printers")]
    [HasPermission("Settings.View")]
    public async Task<ActionResult<IReadOnlyList<TerminalPrinterDetails>>> Printers(
        int id,
        [FromServices] TerminalPrinterReader printers,
        CancellationToken cancellationToken)
    {
        var result = await printers.ListAsync(id, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPut("{id:int}/printers/{kind}")]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<TerminalPrinterDetails>> SetPrinter(
        int id,
        string kind,
        SetTerminalPrinterRequest request,
        [FromServices] TerminalPrinterService printers,
        CancellationToken cancellationToken)
    {
        var result = await printers.SetAsync(id, kind, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}/printers/{kind}")]
    [HasPermission("Settings.Update")]
    public async Task<IActionResult> RemovePrinter(
        int id,
        string kind,
        [FromServices] TerminalPrinterService printers,
        CancellationToken cancellationToken)
    {
        var result = await printers.RemoveAsync(id, kind, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    /// <summary>What a terminal prints with: its printers and the templates they use.</summary>
    [HttpGet("{id:int}/print-config")]
    [HasPermission("Printing.Use")]
    public async Task<ActionResult<TerminalPrintConfig>> PrintConfig(
        int id,
        [FromServices] TerminalPrinterReader printers,
        CancellationToken cancellationToken)
    {
        var result = await printers.GetConfigAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
