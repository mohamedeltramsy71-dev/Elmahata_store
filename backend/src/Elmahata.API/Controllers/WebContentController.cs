using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Elmahata.Domain.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebContentController(WebCatalogScope scope, WebContent content, WebContact contact) : ApiControllerBase
{
    private const string Store = "~/api/v1/store";
    private const string Admin = "~/api/v1/web-admin";

    [AllowAnonymous, HttpGet(Store + "/pages")]
    public async Task<ActionResult<IReadOnlyList<WebPageCard>>> Pages(CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        return branch.IsSuccess ? Ok(await content.PagesAsync(branch.Value, true, token)) : branch.Error.ToResponse();
    }

    [AllowAnonymous, HttpGet(Store + "/pages/{slug}")]
    public async Task<ActionResult<WebPageDetail>> Page(string slug, CancellationToken token, int salesDays = 30)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await content.PageAsync(branch.Value, slug, salesDays, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [AllowAnonymous, HttpGet(Store + "/videos")]
    public async Task<ActionResult<IReadOnlyList<WebVideoDetails>>> Videos(WebVideoPosition? position, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        return branch.IsSuccess ? Ok(await content.VideosAsync(branch.Value, true, position, token)) : branch.Error.ToResponse();
    }

    [AllowAnonymous, HttpGet(Store + "/contact")]
    public async Task<ActionResult<PublicWebContact>> ContactOptions(CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        return branch.IsSuccess ? Ok(await contact.PublicAsync(branch.Value, token)) : branch.Error.ToResponse();
    }

    [AllowAnonymous, HttpPost(Store + "/contact")]
    [EnableRateLimiting(RateLimitPolicies.Login)]
    public async Task<ActionResult<WebContactReceipt>> SendContact(PostWebContactRequest request, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await contact.SubmitAsync(branch.Value, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [AllowAnonymous, HttpGet(Store + "/contact/{id:guid}")]
    public async Task<ActionResult<WebContactReceipt>> ContactStatus(Guid id, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await contact.StatusAsync(branch.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet(Admin + "/contact")]
    [HasPermission("WebContact.View")]
    public async Task<ActionResult<IReadOnlyList<WebContactAdminRow>>> ContactList(int? branchId, long? beforeId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsSuccess ? Ok(await contact.ListAsync(branch.Value, beforeId, token)) : branch.Error.ToResponse();
    }

    [HttpPost(Admin + "/contact/{id:long}/retry")]
    [HasPermission("WebContact.Update")]
    public async Task<ActionResult<WebContactReceipt>> RetryContact(long id, int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await contact.RetryAsync(branch.Value, id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet(Admin + "/pages")]
    [HasPermission("WebPages.View")]
    public async Task<ActionResult<IReadOnlyList<WebPageCard>>> AdminPages(int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsSuccess ? Ok(await content.PagesAsync(branch.Value, false, token)) : branch.Error.ToResponse();
    }

    [HttpPost(Admin + "/pages")]
    [HasPermission("WebPages.Create")]
    [Idempotent]
    public Task<ActionResult<WebPageCard>> CreatePage(int? branchId, WebPageRequest request, CancellationToken token) =>
        SavePage(null, branchId, request, token);

    [HttpPut(Admin + "/pages/{id:long}")]
    [HasPermission("WebPages.Update")]
    public Task<ActionResult<WebPageCard>> UpdatePage(long id, int? branchId, WebPageRequest request, CancellationToken token) =>
        SavePage(id, branchId, request, token);

    [HttpDelete(Admin + "/pages/{id:long}")]
    [HasPermission("WebPages.Delete")]
    public async Task<IActionResult> DeletePage(long id, int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await content.DeletePageAsync(branch.Value, id, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    private async Task<ActionResult<WebPageCard>> SavePage(long? id, int? branchId, WebPageRequest request, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await content.SavePageAsync(branch.Value, id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet(Admin + "/videos")]
    [HasPermission("Videos.View")]
    public async Task<ActionResult<IReadOnlyList<WebVideoDetails>>> AdminVideos(int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsSuccess ? Ok(await content.VideosAsync(branch.Value, false, null, token)) : branch.Error.ToResponse();
    }

    [HttpPost(Admin + "/videos")]
    [HasPermission("Videos.Create")]
    [Idempotent]
    public Task<ActionResult<WebVideoDetails>> CreateVideo(int? branchId, WebVideoRequest request, CancellationToken token) =>
        SaveVideo(null, branchId, request, token);

    [HttpPut(Admin + "/videos/{id:long}")]
    [HasPermission("Videos.Update")]
    public Task<ActionResult<WebVideoDetails>> UpdateVideo(long id, int? branchId, WebVideoRequest request, CancellationToken token) =>
        SaveVideo(id, branchId, request, token);

    [HttpDelete(Admin + "/videos/{id:long}")]
    [HasPermission("Videos.Delete")]
    public async Task<IActionResult> DeleteVideo(long id, int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await content.DeleteVideoAsync(branch.Value, id, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }

    private async Task<ActionResult<WebVideoDetails>> SaveVideo(long? id, int? branchId, WebVideoRequest request, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await content.SaveVideoAsync(branch.Value, id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
