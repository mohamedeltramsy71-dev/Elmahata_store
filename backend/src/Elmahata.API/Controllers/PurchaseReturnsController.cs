using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Purchasing;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Branch-scoped purchase returns against posted purchase invoices.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PurchaseReturnsController : ApiControllerBase
{
    private readonly PurchaseReturnService _returns;
    private readonly PurchaseReturnReader _reader;

    public PurchaseReturnsController(PurchaseReturnService returns, PurchaseReturnReader reader)
    {
        _returns = returns;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("PurchaseReturns.View")]
    public async Task<ActionResult<PagedResult<PurchaseReturnSummary>>> List(
        [FromQuery] PurchaseReturnListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.ListAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:long}")]
    [HasPermission("PurchaseReturns.View")]
    public async Task<ActionResult<PurchaseReturnDetails>> Get(
        long id,
        CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("PurchaseReturns.Create")]
    [Idempotent]
    public async Task<ActionResult<PurchaseReturnDetails>> Create(
        CreatePurchaseReturnRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _returns.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }
}