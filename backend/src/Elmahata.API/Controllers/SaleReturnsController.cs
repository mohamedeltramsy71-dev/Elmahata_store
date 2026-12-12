using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Sales;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SaleReturnsController : ApiControllerBase
{
    private readonly SaleReturnService _returns;

    public SaleReturnsController(SaleReturnService returns)
    {
        _returns = returns;
    }

    [HttpGet("{id:long}")]
    [HasPermission("SalesReturns.View")]
    public async Task<ActionResult<SaleReturnDetails>> Get(long id, CancellationToken cancellationToken)
    {
        var result = await _returns.GetAsync(id, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("SalesReturns.Create")]
    [Idempotent]
    public async Task<ActionResult<SaleReturnDetails>> Create(SaleReturnRequest request, CancellationToken cancellationToken)
    {
        var result = await _returns.CreateAsync(request, cancellationToken);
        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }
}
