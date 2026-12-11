using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Purchasing;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Branch-scoped purchase invoices.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PurchaseInvoicesController : ApiControllerBase
{
    private readonly PurchaseInvoiceService _invoices;
    private readonly PurchaseInvoiceReader _reader;

    public PurchaseInvoicesController(PurchaseInvoiceService invoices, PurchaseInvoiceReader reader)
    {
        _invoices = invoices;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Purchases.View")]
    public async Task<ActionResult<PagedResult<PurchaseInvoiceSummary>>> List(
        [FromQuery] PurchaseInvoiceListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.ListAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:long}")]
    [HasPermission("Purchases.View")]
    public async Task<ActionResult<PurchaseInvoiceDetails>> Get(
        long id,
        CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Purchases.Create")]
    [Idempotent]
    public async Task<ActionResult<PurchaseInvoiceDetails>> Create(
        CreatePurchaseInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _invoices.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/cancel")]
    [HasPermission("Purchases.Cancel")]
    [Idempotent]
    public async Task<ActionResult<PurchaseInvoiceDetails>> Cancel(
        long id,
        CancelPurchaseInvoiceRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _invoices.CancelAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}