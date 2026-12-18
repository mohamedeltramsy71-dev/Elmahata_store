using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Shipping;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShippingOrdersController(ShippingDispatchService dispatch) : ApiControllerBase
{
    [HttpPost("{id:long}/dispatch")]
    [HasPermission("ShippingOrders.Update")]
    public async Task<ActionResult<SaleShipment>> Dispatch(long id, [FromQuery] int? branchId,
        DispatchShippingOrderRequest request, CancellationToken token)
    {
        var result = await dispatch.DispatchAsync(id, branchId, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
