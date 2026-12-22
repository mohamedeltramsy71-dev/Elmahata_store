using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebPaymentProofAdminController(WebCatalogScope scope, WebPaymentProofs proofs, WebReceiptPosting receipts, WebOrderPayments payments) : ApiControllerBase
{
    private const string Path = "~/api/v1/web-admin/proofs";

    [HttpGet(Path)]
    [HasPermission("WebPaymentProofs.View")]
    public async Task<ActionResult<IReadOnlyList<WebProofDetails>>> List([FromQuery] int? branchId, [FromQuery] long? orderId,
        [FromQuery] long? afterId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsFailure ? branch.Error.ToResponse() : Ok(await proofs.ReviewAsync(branch.Value, orderId, afterId, token));
    }

    [HttpGet(Path + "/{id:long}/image")]
    [HasPermission("WebPaymentProofs.View")]
    public async Task<IActionResult> Image(long id, [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await proofs.ReviewImageAsync(branch.Value, id, token);
        if (result.IsFailure) return result.Error.ToResponse();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(result.Value.Bytes, result.Value.ContentType);
    }

    [HttpGet("~/api/v1/web-admin/refunds")]
    [HasPermission("WebPaymentProofs.View")]
    public async Task<ActionResult<IReadOnlyList<WebRefundDueDetails>>> Refunds([FromQuery] int? branchId, [FromQuery] long? afterId,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsFailure ? branch.Error.ToResponse() : Ok(await payments.ReviewAsync(branch.Value, afterId, token));
    }

    [HttpPost(Path + "/{id:long}/approve")]
    [HasPermission("WebPaymentProofs.Approve")]
    [Idempotent]
    public async Task<ActionResult<WebReceiptDetails>> Approve(long id, WebProofApproveRequest request, [FromQuery] int? branchId,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await receipts.ApproveAsync(branch.Value, id, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost(Path + "/{id:long}/reject")]
    [HasPermission("WebPaymentProofs.Update")]
    [Idempotent]
    public async Task<IActionResult> Reject(long id, WebProofRejectRequest request, [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await proofs.RejectAsync(branch.Value, id, request.Reason, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }
}
