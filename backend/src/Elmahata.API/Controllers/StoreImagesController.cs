using System.Security.Cryptography;
using Elmahata.API.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Net.Http.Headers;

namespace Elmahata.API.Controllers;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoreImagesController(WebCatalogScope scope, WebProductImages images) : ApiControllerBase
{
    [HttpGet("~/api/v1/store/products/{listingId:long}/images")]
    public async Task<ActionResult<IReadOnlyList<WebProductImageDetails>>> List(long listingId, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        return branch.IsSuccess ? Ok(await images.ListAsync(branch.Value, listingId, true, token)) : branch.Error.ToResponse();
    }

    [HttpGet("~/api/v1/store/images/{id:long}")]
    public Task<IActionResult> Get(long id, CancellationToken token) => ReadAsync(id, null, token);

    [HttpGet("~/api/v1/store/images/{id:long}/variants/{width:int}")]
    public Task<IActionResult> GetVariant(long id, int width, CancellationToken token) => ReadAsync(id, width, token);

    private async Task<IActionResult> ReadAsync(long id, int? width, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure)
        {
            return branch.Error.ToResponse();
        }

        var headers = Request.GetTypedHeaders();
        if (headers.IfNoneMatch.Count > 0 && headers.IfMatch.Count == 0)
        {
            var version = await images.PublicVersionAsync(branch.Value, id, token, width);
            if (version.IsFailure) return version.Error.ToResponse();
            var tag = CatalogTag(version.Value);
            if (headers.IfNoneMatch.Any(candidate => candidate.Equals(EntityTagHeaderValue.Any) ||
                candidate.Compare(tag, useStrongComparison: false)))
            {
                Response.Headers.CacheControl = "public, no-cache";
                Response.GetTypedHeaders().ETag = tag;
                return StatusCode(StatusCodes.Status304NotModified);
            }
        }

        var result = await images.ReadAsync(branch.Value, id, publicOnly: true, token, width);
        if (result.IsFailure) return result.Error.ToResponse();
        Response.Headers.CacheControl = "public, no-cache";
        return new FileContentResult(result.Value.Bytes, result.Value.ContentType)
        {
            EntityTag = CatalogTag(result.Value.ObjectKey),
        };
    }

    private static EntityTagHeaderValue CatalogTag(Guid objectKey) =>
        new($"\"{Convert.ToHexString(SHA256.HashData(objectKey.ToByteArray()))}\"");
}
