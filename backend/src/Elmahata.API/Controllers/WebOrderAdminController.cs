using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebOrderAdminController(WebCatalogScope scope, WebOrderLifecycle lifecycle) : ApiControllerBase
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
