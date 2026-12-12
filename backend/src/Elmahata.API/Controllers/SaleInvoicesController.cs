using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Sales;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SaleInvoicesController : ApiControllerBase
{
    private readonly CashierItemReader _items;
    private readonly SalePreviewService _previews;

    public SaleInvoicesController(CashierItemReader items, SalePreviewService previews)
    {
        _items = items;
        _previews = previews;
    }

    [HttpGet("items")]
    [HasPermission("Sales.Create")]
    public async Task<ActionResult<PagedResult<CashierItem>>> Items(
        [FromQuery] CashierItemSearchQuery request,
        CancellationToken cancellationToken)
    {
        var result = await _items.SearchAsync(request, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("items/lookup")]
    [HasPermission("Sales.Create")]
    public async Task<ActionResult<CashierLookupResult>> Lookup(
        [FromQuery] CashierItemLookupQuery request,
        CancellationToken cancellationToken)
    {
        var result = await _items.LookupAsync(request, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost("preview")]
    [HasPermission("Sales.Create")]
    public async Task<ActionResult<SalePreview>> Preview(
        SalePreviewRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _previews.PreviewAsync(request, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
