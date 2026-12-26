using System.ComponentModel.DataAnnotations;
using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Elmahata.API.Controllers;

public sealed class WebCodeRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), StringLength(6, MinimumLength = 6, ErrorMessage = ValidationMessages.MaxLength)]
    public string Code { get; init; } = string.Empty;
}

public sealed class HideWebReviewRequest
{
    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebReviewController(WebCatalogScope scope, WebReviewAccess access, WebReviews reviews, WebCatalogDiscovery catalog)
    : ApiControllerBase
{
    private const string Admin = "~/api/v1/web-admin";
    private const string Store = "~/api/v1/store";

    [HttpGet(Store + "/orders/{id:guid}/tracking")]
    [AllowAnonymous]
    public async Task<ActionResult<WebGuestTracking>> Tracking(Guid id, [FromHeader(Name = "X-Order-Grant")] string? grant, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await access.TrackAsync(branch.Value, id, grant ?? string.Empty, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost(Store + "/orders/{id:guid}/request-code")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<IActionResult> RequestCode(Guid id, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsSuccess) await access.RequestCodeAsync(branch.Value, id, token);
        return Accepted();
    }

    [HttpPost(Store + "/orders/{id:guid}/verify-code")]
    [AllowAnonymous]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<ActionResult<WebOrderGrant>> VerifyCode(Guid id, WebCodeRequest request, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await access.VerifyCodeAsync(branch.Value, id, request.Code, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet(Store + "/reviews")]
    [AllowAnonymous]
    public async Task<ActionResult<WebReviewPage>> StoreReviews(long? beforeId, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        return branch.IsSuccess ? Ok(await reviews.PublicAsync(branch.Value, null, beforeId, token)) : branch.Error.ToResponse();
    }

    [HttpGet(Store + "/products/{slug}/reviews")]
    [AllowAnonymous]
    public async Task<ActionResult<WebReviewPage>> ProductReviews(string slug, long? beforeId, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var product = await catalog.DetailAsync(branch.Value, slug, token);
        if (product.IsFailure) return product.Error.ToResponse();
        var result = await reviews.ProductAsync(branch.Value, product.Value.Product.Id, beforeId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet(Admin + "/reviews")]
    [HasPermission("Reviews.View")]
    public async Task<ActionResult<IReadOnlyList<AdminWebReview>>> ReviewList(int? branchId, long? beforeId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsSuccess ? Ok(await reviews.AdminAsync(branch.Value, beforeId, token)) : branch.Error.ToResponse();
    }

    [HttpPost(Admin + "/reviews/{id:long}/hide")]
    [HasPermission("Reviews.Delete")]
    [Idempotent]
    public async Task<IActionResult> Hide(long id, int? branchId, HideWebReviewRequest request, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await reviews.HideAsync(branch.Value, id, request.Reason, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpPost(Admin + "/orders/{id:long}/revoke-guest-access")]
    [HasPermission("WebOrders.Update")]
    [Idempotent]
    public async Task<IActionResult> RevokeGuestAccess(long id, int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await access.RevokeAsync(branch.Value, id, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    [HttpPost(Admin + "/orders/{id:long}/review-grant")]
    [HasPermission("WebOrders.Update")]
    public async Task<ActionResult<WebOrderGrant>> IssueReview(long id, int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await access.IssueReviewAsync(branch.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
