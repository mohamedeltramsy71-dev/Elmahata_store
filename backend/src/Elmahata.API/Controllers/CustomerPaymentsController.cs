using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Customers;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomerPaymentsController : ApiControllerBase
{
    private readonly CustomerPaymentService _payments;

    public CustomerPaymentsController(CustomerPaymentService payments)
    {
        _payments = payments;
    }

    [HttpGet("{id:long}")]
    [HasPermission("CustomerPayments.View")]
    public async Task<ActionResult<CustomerPaymentDetails>> Get(long id, CancellationToken cancellationToken)
    {
        var result = await _payments.GetAsync(id, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("CustomerPayments.Create")]
    [Idempotent]
    public async Task<ActionResult<CustomerPaymentDetails>> Collect(
        CreateCustomerPaymentRequest request, CancellationToken cancellationToken) =>
        ToCreated(await _payments.CollectAsync(request, cancellationToken));

    [HttpPost("refund")]
    [HasPermission("CustomerPayments.Refund")]
    [Idempotent]
    public async Task<ActionResult<CustomerPaymentDetails>> Refund(
        CreateCustomerPaymentRequest request, CancellationToken cancellationToken) =>
        ToCreated(await _payments.RefundAsync(request, cancellationToken));

    [HttpPost("{id:long}/void")]
    [HasPermission("CustomerPayments.Void")]
    [Idempotent]
    public async Task<ActionResult<CustomerPaymentDetails>> Void(
        long id, VoidCustomerPaymentRequest request, CancellationToken cancellationToken) =>
        ToCreated(await _payments.VoidAsync(id, request, cancellationToken));

    private ActionResult<CustomerPaymentDetails> ToCreated(Result<CustomerPaymentDetails> result) => result.IsSuccess
        ? CreatedAtAction(nameof(Get), new { id = result.Value.Id }, result.Value)
        : result.Error.ToResponse();
}
