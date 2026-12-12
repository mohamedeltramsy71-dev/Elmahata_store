using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Sales;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ExchangesController : ApiControllerBase
{
    private readonly SaleReturnService _returns;

    public ExchangesController(SaleReturnService returns)
    {
        _returns = returns;
    }

    [HttpGet("{id:long}")]
    [HasPermission("SalesReturns.View")]
    public async Task<ActionResult<ExchangeDetails>> Get(long id, CancellationToken cancellationToken)
    {
        var result = await _returns.GetExchangeAsync(id, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("SalesReturns.Create")]
    [HasPermission("Sales.Create")]
    [Idempotent]
    public async Task<ActionResult<ExchangeDetails>> Create(PostExchangeRequest request, CancellationToken cancellationToken)
    {
        var result = await _returns.ExchangeAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        if (result.Value.PriceChange is { } changed)
        {
            return Conflict(changed);
        }

        var exchange = result.Value.Exchange!;
        return CreatedAtAction(nameof(Get), new { id = exchange.Id }, exchange);
    }
}
