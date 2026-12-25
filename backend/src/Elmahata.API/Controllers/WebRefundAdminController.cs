using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebRefundAdminController(WebCatalogScope scope, WebRefundPosting refunds, WebRefusalResolution refusals) : ApiControllerBase
{
    private const string Refunds = "~/api/v1/web-admin/refunds/{id:long}";
    private const string Refusals = "~/api/v1/web-admin/refusal-balances/{id:long}";

    [HttpGet(Refunds + "/payments")]
    [HasPermission("WebRefunds.View")]
    public async Task<ActionResult<IReadOnlyList<WebRefundPaymentDetails>>> Payments(long id, [FromQuery] int? branchId,
        [FromQuery] long? afterId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        return Ok(await refunds.HistoryAsync(branch.Value, id, afterId, token));
    }

    [HttpPost(Refunds + "/pay")]
    [HasPermission("WebRefunds.Pay")]
    [Idempotent]
    public async Task<ActionResult<WebRefundPaymentDetails>> Pay(long id, PayWebRefundRequest request,
        [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await refunds.PayAsync(branch.Value, id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet(Refusals)]
    [HasPermission("WebRefunds.View")]
    public async Task<ActionResult<WebRefusalDetails>> Refusal(long id, [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await refusals.ReadAsync(branch.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost(Refusals + "/resolve")]
    [HasPermission("WebRefunds.ResolveRefusal")]
    [Idempotent]
    public async Task<ActionResult<WebRefusalDetails>> ResolveRefusal(long id, ResolveWebRefusalRequest request,
        [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await refusals.ResolveAsync(branch.Value, id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
