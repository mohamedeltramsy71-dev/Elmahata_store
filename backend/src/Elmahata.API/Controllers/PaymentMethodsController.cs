using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Payments;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Payment methods (cash, wallets, etc.) shared across branches.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PaymentMethodsController : ApiControllerBase
{
    private readonly PaymentMethodService _methods;
    private readonly PaymentMethodReader _reader;

    public PaymentMethodsController(PaymentMethodService methods, PaymentMethodReader reader)
    {
        _methods = methods;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("PaymentMethods.View")]
    public async Task<ActionResult<IReadOnlyList<PaymentMethodDetails>>> List(
        [FromQuery] bool includeInactive = false,
        CancellationToken cancellationToken = default) =>
        Ok(await _reader.ListAsync(includeInactive, cancellationToken));

    [HttpPost]
    [HasPermission("PaymentMethods.Create")]
    public async Task<ActionResult<PaymentMethodDetails>> Create(
        CreatePaymentMethodRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _methods.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("PaymentMethods.Update")]
    public async Task<ActionResult<PaymentMethodDetails>> Update(
        int id,
        UpdatePaymentMethodRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _methods.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
