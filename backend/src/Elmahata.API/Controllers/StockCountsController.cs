using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Counting sessions. A variant in an open session is frozen until it ends.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StockCountsController : ApiControllerBase
{
    private readonly StockCountReader _reader;
    private readonly StockCountService _counts;
    private readonly StockCountEntryService _entries;
    private readonly StockCountPostingService _posting;

    public StockCountsController(
        StockCountReader reader,
        StockCountService counts,
        StockCountEntryService entries,
        StockCountPostingService posting)
    {
        _reader = reader;
        _counts = counts;
        _entries = entries;
        _posting = posting;
    }

    [HttpGet]
    [HasPermission("Stocktake.View")]
    public async Task<ActionResult<PagedResult<StockCountListItem>>> List(
        [FromQuery] StockCountListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.ListAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:int}")]
    [HasPermission("Stocktake.View")]
    public async Task<ActionResult<StockCountDetails>> Get(int id, CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    /// <summary>Starts a count and freezes the variants in its scope.</summary>
    [HttpPost]
    [HasPermission("Stocktake.Create")]
    [Idempotent]
    public async Task<ActionResult<StockCountListItem>> Start(
        StartStockCountRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _counts.StartAsync(request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }

    /// <summary>Ends an open count without any movement, and lifts the freeze.</summary>
    [HttpPost("{id:int}/cancel")]
    [HasPermission("Stocktake.Create")]
    [Idempotent]
    public async Task<ActionResult<StockCountListItem>> Cancel(int id, CancellationToken cancellationToken)
    {
        var result = await _counts.CancelAsync(id, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    /// <summary>Saves what was counted. A variant that is sent again replaces its earlier entry.</summary>
    [HttpPut("{id:int}/lines")]
    [HasPermission("Stocktake.Create")]
    [Idempotent]
    public async Task<ActionResult<StockCountLinesResult>> SaveLines(
        int id,
        CountLinesRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _entries.SaveAsync(id, request, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    /// <summary>Posts the differences as stocktake movements, ends the session and lifts the freeze.</summary>
    [HttpPost("{id:int}/post")]
    [HasPermission("Stocktake.Approve")]
    [Idempotent]
    public async Task<ActionResult<StockCountPostResult>> Post(int id, CancellationToken cancellationToken)
    {
        var result = await _posting.PostAsync(id, cancellationToken);

        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
