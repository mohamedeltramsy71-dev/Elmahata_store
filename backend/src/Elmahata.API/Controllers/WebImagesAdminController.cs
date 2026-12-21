using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebImagesAdminController(WebCatalogScope scope, WebProductImages images) : ApiControllerBase
{
    private const string Path = "~/api/v1/web-admin/products/{listingId:long}/images";

    [HttpGet(Path)]
    [HasPermission("WebProducts.View")]
    public async Task<ActionResult<IReadOnlyList<WebProductImageDetails>>> List(long listingId, [FromQuery] int? branchId,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsSuccess ? Ok(await images.ListAsync(branch.Value, listingId, false, token)) : branch.Error.ToResponse();
    }

    [HttpGet("~/api/v1/web-admin/images/{id:long}")]
    [HasPermission("WebProducts.View")]
    public async Task<IActionResult> Get(long id, [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure)
        {
            return branch.Error.ToResponse();
        }

        var result = await images.ReadAsync(branch.Value, id, false, token);
        return result.IsSuccess ? File(result.Value.Bytes, result.Value.ContentType) : result.Error.ToResponse();
    }

    [HttpPost(Path)]
    [HasPermission("WebProducts.Update")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(WebProductImages.MaxBytes + 65536)]
    [RequestFormLimits(MultipartBodyLengthLimit = WebProductImages.MaxBytes)]
    public async Task<ActionResult<WebProductImageDetails>> Upload(long listingId, IFormFile? file,
        [FromForm] long? listingVariantId, [FromForm] string? altText, [FromForm] int? sortOrder,
        [FromForm] bool? isCover, [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure)
        {
            return branch.Error.ToResponse();
        }

        if (file is null || file.Length is <= 0 or > WebProductImages.MaxBytes)
        {
            return BadRequest();
        }

        using var content = new MemoryStream((int)file.Length);
        await file.CopyToAsync(content, token);
        var result = await images.UploadAsync(branch.Value, listingId, listingVariantId, altText, sortOrder ?? 0,
            isCover ?? false, content.ToArray(), token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPut(Path + "/{id:long}")]
    [HasPermission("WebProducts.Update")]
    public async Task<ActionResult<WebProductImageDetails>> Update(long listingId, long id, WebImageUpdateRequest request,
        [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure)
        {
            return branch.Error.ToResponse();
        }

        var result = await images.UpdateAsync(branch.Value, listingId, id, request.AltText, request.SortOrder, request.IsCover, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpDelete(Path + "/{id:long}")]
    [HasPermission("WebProducts.Delete")]
    public async Task<IActionResult> Delete(long listingId, long id, [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure)
        {
            return branch.Error.ToResponse();
        }

        var result = await images.DeleteAsync(branch.Value, listingId, id, token);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }
}

public sealed record WebImageUpdateRequest(string? AltText, int SortOrder, bool IsCover);
