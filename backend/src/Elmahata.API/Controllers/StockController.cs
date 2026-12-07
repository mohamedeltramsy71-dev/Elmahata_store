using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Quantities of the branch, its ledger, and the changes a person may make by hand.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StockController : ApiControllerBase
{
    private readonly StockReader _reader;
    private readonly StockOperationService _operations;

    public StockController(StockReader reader, StockOperationService operations)
    {
        _reader = reader;
        _operations = operations;
    }

    [HttpGet]
    [HasPermission("Stock.View")]
    public async Task<ActionResult<PagedResult<StockListItem>>> List(
        [FromQuery] StockListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.ListAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    /// <summary>Variants at or under their reorder level.</summary>
    [HttpGet("low")]
    [HasPermission("Stock.View")]
    public async Task<ActionResult<PagedResult<StockListItem>>> Low(
        [FromQuery] StockListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.ListLowAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("movements")]
    [HasPermission("Stock.View")]
    public async Task<ActionResult<PagedResult<MovementItem>>> Movements(
        [FromQuery] MovementListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.MovementsAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("movements/summary")]
    [HasPermission("Stock.View")]
    public async Task<ActionResult<IReadOnlyList<MovementSummaryItem>>> Summary(
        [FromQuery] MovementSummaryQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.SummaryAsync(query, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("adjust")]
    [HasPermission("Stock.Adjust")]
    [Idempotent]
    public async Task<ActionResult<IReadOnlyList<StockOperationLine>>> Adjust(
        AdjustStockRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _operations.AdjustAsync(request, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("transfer")]
    [HasPermission("Stock.Transfer")]
    [Idempotent]
    public async Task<ActionResult<IReadOnlyList<StockOperationLine>>> Transfer(
        TransferStockRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _operations.TransferAsync(request, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
