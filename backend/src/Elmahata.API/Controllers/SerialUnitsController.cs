using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Pieces that are followed by their IMEI or serial number.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SerialUnitsController : ApiControllerBase
{
    private readonly ProductUnitReader _reader;
    private readonly ProductUnitOperationService _operations;

    public SerialUnitsController(ProductUnitReader reader, ProductUnitOperationService operations)
    {
        _reader = reader;
        _operations = operations;
    }

    [HttpGet]
    [HasPermission("SerialUnits.View")]
    public async Task<ActionResult<PagedResult<ProductUnitItem>>> List(
        [FromQuery] UnitListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.ListAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    /// <summary>Finds a piece by either of its numbers, written in any digits.</summary>
    [HttpGet("lookup")]
    [HasPermission("SerialUnits.View")]
    public async Task<ActionResult<UnitLookupResult>> Lookup(
        [FromQuery] UnitLookupQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.LookupAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:long}")]
    [HasPermission("SerialUnits.View")]
    public async Task<ActionResult<ProductUnitItem>> Get(long id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("SerialUnits.Manage")]
    [Idempotent]
    public async Task<ActionResult<IReadOnlyList<RegisteredUnit>>> Register(
        RegisterUnitsBody body,
        CancellationToken cancellationToken)
    {
        var result = await _operations.RegisterAsync(body, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    /// <summary>Moves a piece between goods and storage inside its branch.</summary>
    [HttpPost("{id:long}/move")]
    [HasPermission("Stock.Transfer")]
    [Idempotent]
    public async Task<ActionResult<RegisteredUnit>> Move(
        long id,
        MoveUnitRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _operations.MoveAsync(id, request, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
