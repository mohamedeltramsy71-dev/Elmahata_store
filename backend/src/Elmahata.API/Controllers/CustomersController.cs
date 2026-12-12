using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Customers;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CustomersController : ApiControllerBase
{
    private readonly CustomerService _customers;
    private readonly CustomerStatementReader _statements;

    public CustomersController(CustomerService customers, CustomerStatementReader statements)
    {
        _customers = customers;
        _statements = statements;
    }

    [HttpGet]
    [HasPermission("Customers.View")]
    public async Task<ActionResult<PagedResult<CustomerItem>>> List(
        [FromQuery] CustomerListQuery request,
        CancellationToken cancellationToken)
    {
        var result = await _customers.ListAsync(request, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:int}")]
    [HasPermission("Customers.View")]
    public async Task<ActionResult<CustomerDetails>> Get(
        int id,
        [FromQuery] int? branchId,
        CancellationToken cancellationToken)
    {
        var result = await _customers.GetAsync(id, branchId, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/invoices")]
    [HasPermission("Customers.View")]
    public async Task<ActionResult<PagedResult<CustomerInvoiceItem>>> Invoices(
        int id,
        [FromQuery] CustomerInvoicesQuery request,
        CancellationToken cancellationToken)
    {
        var result = await _customers.ListInvoicesAsync(id, request, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Customers.Create")]
    public async Task<ActionResult<CustomerItem>> Create(
        CreateCustomerRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _customers.CreateAsync(request, cancellationToken);
        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        var customer = result.Value.Customer;
        return result.Value.Created
            ? CreatedAtAction(nameof(Get), new { id = customer.Id }, customer)
            : Ok(customer);
    }

    [HttpGet("{id:int}/statement")]
    [HasPermission("Customers.ViewStatement")]
    public async Task<ActionResult<CustomerStatement>> Statement(
        int id, [FromQuery] CustomerStatementQuery request, CancellationToken cancellationToken)
    {
        var result = await _statements.GetAsync(id, request, cancellationToken);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
