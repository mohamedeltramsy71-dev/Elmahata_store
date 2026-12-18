using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Shipping;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShippingSettlementsController(CarrierSettlementService settlements) : ApiControllerBase
{
    [HttpPost("preview")]
    [HasPermission("CarrierSettlements.Create")]
    public async Task<ActionResult<CarrierSettlementPreview>> Preview(CarrierSettlementPreviewRequest request,
        CancellationToken token)
    {
        var result = await settlements.PreviewAsync(request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("CarrierSettlements.Create")]
    [Idempotent]
    public async Task<ActionResult<PostedCarrierSettlement>> Post(PostCarrierSettlementRequest request,
        CancellationToken token)
    {
        var result = await settlements.PostAsync(request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/reverse")]
    [HasPermission("CarrierSettlements.Reverse")]
    [Idempotent]
    public async Task<ActionResult<PostedCarrierSettlement>> Reverse(long id, ReverseCarrierSettlementRequest request,
        CancellationToken token)
    {
        var result = await settlements.ReverseAsync(id, request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }
}
