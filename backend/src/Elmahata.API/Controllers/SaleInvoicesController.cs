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
    private readonly SaleInvoiceReader _invoices;
    private readonly SaleDocumentReader _documents;
    private readonly ISaleDocumentFiles _files;

    public SaleInvoicesController(
        CashierItemReader items, SalePreviewService previews, SalePostingService posting, SaleCancellationService cancellations,
        SaleInvoiceReader invoices, SaleDocumentReader documents, ISaleDocumentFiles files)
    {
        _items = items;
        _previews = previews;
        _posting = posting;
        _cancellations = cancellations;
        _invoices = invoices;
        _documents = documents;
        _files = files;
    }

    [HttpGet]
    [HasPermission("Invoices.View")]
    public async Task<ActionResult<SaleInvoiceList>> List(
        [FromQuery] SaleInvoiceListQuery request, CancellationToken cancellationToken)
    {
        var result = await _invoices.ListAsync(request, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("export/xlsx")]
    [HasPermission("Invoices.View")]
    [HasPermission("Invoices.Export")]
    public async Task<IActionResult> ExportExcel([FromQuery] SaleInvoiceFilter request, CancellationToken cancellationToken)
    {
        var result = await _invoices.ExportAsync(request, cancellationToken);
        return result.IsSuccess
            ? File(_files.InvoiceListExcel(result.Value),
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "sale-invoices.xlsx")
            : result.Error.ToResponse();
    }

    [HttpGet("export/pdf")]
    [HasPermission("Invoices.View")]
    [HasPermission("Invoices.Export")]
    public async Task<IActionResult> ExportPdf([FromQuery] SaleInvoiceFilter request, CancellationToken cancellationToken)
    {
        var result = await _invoices.ExportAsync(request, cancellationToken);
        return result.IsSuccess
            ? File(_files.InvoiceListPdf(result.Value), "application/pdf", "sale-invoices.pdf")
            : result.Error.ToResponse();
    }

    [HttpGet("{id:long}/receipt")]
    [HasPermission("Invoices.Print")]
    public async Task<ActionResult<SaleReceipt>> Receipt(long id, [FromQuery] int? terminalId, CancellationToken cancellationToken)
    {
        var result = await _documents.ReceiptAsync(id, terminalId, includePrint: true, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:long}/receipt/pdf")]
    [HasPermission("Invoices.View")]
    [HasPermission("Invoices.Export")]
    public async Task<IActionResult> ReceiptPdf(long id, CancellationToken cancellationToken)
    {
        var result = await _documents.ReceiptAsync(id, terminalId: null, includePrint: false, cancellationToken);
        return result.IsSuccess
            ? File(_files.ReceiptPdf(result.Value), "application/pdf", $"sale-invoice-{id}.pdf")
            : result.Error.ToResponse();
    }

    [HttpGet("{id:long}/warranty")]
    [HasPermission("Warranties.View")]
    public async Task<ActionResult<SaleWarranty>> Warranty(long id, CancellationToken cancellationToken)
    {
        var result = await _documents.WarrantyAsync(id, terminalId: null, includePrint: false, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:long}/warranty/print")]
    [HasPermission("Warranties.Print")]
    public async Task<ActionResult<SaleWarranty>> PrintWarranty(
        long id, [FromQuery] int? terminalId, CancellationToken cancellationToken)
    {
        var result = await _documents.WarrantyAsync(id, terminalId, includePrint: true, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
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
