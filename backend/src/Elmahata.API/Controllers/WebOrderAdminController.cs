using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebOrderAdminController(WebCatalogScope scope, WebOrderLifecycle lifecycle,
    WebOrderFulfillment fulfillment, WebDeliveredReturns returns) : ApiControllerBase
{
    private const string Path = "~/api/v1/web-admin/orders";

    [HttpGet(Path)]
    [HasPermission("WebOrders.View")]
    public async Task<ActionResult<IReadOnlyList<WebOrderReviewItem>>> List([FromQuery] int? branchId,
        [FromQuery] long? afterId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsFailure ? branch.Error.ToResponse() : Ok(await lifecycle.ReviewAsync(branch.Value, afterId, token));
    }

    [HttpGet(Path + "/{id:long}")]
    [HasPermission("WebOrders.View")]
    public async Task<ActionResult<WebOrderAdminDetails>> Details(long id, [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await lifecycle.AdminDetailsAsync(branch.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet(Path + "/{id:long}/fulfillment-lines")]
    [HasPermission("WebOrders.View")]
    public async Task<ActionResult<IReadOnlyList<WebFulfillmentLineDetails>>> FulfillmentLines(long id, [FromQuery] int? branchId,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await fulfillment.LinesAsync(branch.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet(Path + "/{id:long}/fulfillment-lines/{priceLineId:long}/units")]
    [HasPermission("WebOrders.Approve")]
    public async Task<ActionResult<IReadOnlyList<WebFulfillmentUnitOption>>> UnitOptions(long id, long priceLineId,
        [FromQuery] int? branchId, [FromQuery] long? afterId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await fulfillment.UnitOptionsAsync(branch.Value, id, priceLineId, afterId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost(Path + "/{id:long}/confirm")]
    [HasPermission("WebOrders.Approve")]
    [Idempotent]
    public async Task<ActionResult<WebFulfillmentResult>> Confirm(long id, WebFulfillmentRequest request, [FromQuery] int? branchId,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await fulfillment.ConfirmAsync(branch.Value, id, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet(Path + "/{id:long}/returns")]
    [HasPermission("WebReturns.View")]
    public async Task<ActionResult<IReadOnlyList<WebReturnDetails>>> Returns(long id, [FromQuery] int? branchId,
        [FromQuery] long? afterId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await returns.ListAsync(branch.Value, id, afterId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost(Path + "/{id:long}/returns")]
    [HasPermission("WebReturns.Create")]
    [Idempotent]
    public async Task<ActionResult<WebReturnDetails>> PostReturn(long id, PostWebReturnRequest request,
        [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await returns.PostAsync(branch.Value, id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost(Path + "/{id:long}/reject")]
    [HasPermission("WebOrders.Update")]
    [Idempotent]
    public async Task<ActionResult<WebOrderChange>> Reject(long id, WebOrderRejectRequest request, [FromQuery] int? branchId,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await lifecycle.RejectAsync(branch.Value, id, request.Reason, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost(Path + "/{id:long}/requote")]
    [HasPermission("WebOrders.Update")]
    [Idempotent]
    public async Task<ActionResult<WebCheckoutDetails>> Requote(long id, WebOrderRequoteRequest request, [FromQuery] int? branchId,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await lifecycle.RequoteAsync(branch.Value, id, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
