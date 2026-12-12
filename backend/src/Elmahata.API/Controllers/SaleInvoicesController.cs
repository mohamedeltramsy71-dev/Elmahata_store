using Elmahata.API.Common;
using Elmahata.API.Idempotency;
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
    private readonly SalePostingService _posting;
    private readonly SaleCancellationService _cancellations;

    public SaleInvoicesController(
        CashierItemReader items, SalePreviewService previews, SalePostingService posting, SaleCancellationService cancellations)
    {
        _items = items;
        _previews = previews;
        _posting = posting;
        _cancellations = cancellations;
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

    [HttpGet("{id:long}")]
    [HasPermission("Invoices.View")]
    public async Task<ActionResult<PostedSale>> Get(long id, CancellationToken cancellationToken)
    {
        var result = await _posting.GetAsync(id, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Sales.Create")]
    [Idempotent]
    public async Task<ActionResult<PostedSale>> Create(PostSaleRequest request, CancellationToken cancellationToken)
    {
        var result = await _posting.PostAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        if (result.Value.PriceChange is { } priceChange)
        {
            return Conflict(priceChange);
        }

        var invoice = result.Value.Sale!;
        return CreatedAtAction(nameof(Get), new { id = invoice.Id }, invoice);
    }

    [HttpPost("{id:long}/cancel")]
    [HasPermission("Invoices.CancelApproved")]
    [Idempotent]
    public async Task<ActionResult<SaleCancellationDetails>> Cancel(
        long id, CancelSaleRequest request, CancellationToken cancellationToken)
    {
        var result = await _cancellations.CancelAsync(id, request, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
