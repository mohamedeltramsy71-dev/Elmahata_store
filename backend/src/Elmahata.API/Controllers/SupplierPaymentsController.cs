using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Purchasing;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Branch-scoped supplier payments and cash refunds.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SupplierPaymentsController : ApiControllerBase
{
    private readonly SupplierPaymentService _payments;
    private readonly SupplierPaymentReader _reader;

    public SupplierPaymentsController(SupplierPaymentService payments, SupplierPaymentReader reader)
    {
        _payments = payments;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("SupplierPayments.View")]
    public async Task<ActionResult<PagedResult<SupplierPaymentSummary>>> List(
        [FromQuery] SupplierPaymentListQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.ListAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:long}")]
    [HasPermission("SupplierPayments.View")]
    public async Task<ActionResult<SupplierPaymentDetails>> Get(
        long id,
        CancellationToken cancellationToken)
    {
        var result = await _reader.GetAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("SupplierPayments.Create")]
    [Idempotent]
    public async Task<ActionResult<SupplierPaymentDetails>> Create(
        CreateSupplierPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _payments.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/void")]
    [HasPermission("SupplierPayments.Void")]
    [Idempotent]
    public async Task<ActionResult<SupplierPaymentDetails>> Void(
        long id,
        VoidSupplierPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _payments.VoidAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}