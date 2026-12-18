using System.Security.Cryptography;
using System.Text;
using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Shipping;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShippingOrdersController(ShippingDispatchService dispatch, ShippingDeliveryService delivery) : ApiControllerBase
{
    [HttpPost("{id:long}/dispatch")]
    [HasPermission("ShippingOrders.Update")]
    public async Task<ActionResult<SaleShipment>> Dispatch(long id, [FromQuery] int? branchId,
        DispatchShippingOrderRequest request, CancellationToken token)
    {
        var result = await dispatch.DispatchAsync(id, branchId, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/deliver")]
    [HasPermission("ShippingOrders.ConfirmCollection")]
    public async Task<ActionResult<SaleShipment>> Deliver(long id, [FromQuery] int? branchId,
        ConfirmShippingDeliveryRequest request, [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken token)
    {
        var fingerprint = string.IsNullOrWhiteSpace(key)
            ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.Trim())));
        var result = await delivery.ConfirmAsync(id, branchId, request, fingerprint, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
