using Elmahata.API.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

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
    public async Task<IActionResult> Get(long id, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure)
        {
            return branch.Error.ToResponse();
        }

        var result = await images.ReadAsync(branch.Value, id, true, token);
        return result.IsSuccess ? File(result.Value.Bytes, result.Value.ContentType) : result.Error.ToResponse();
    }
}
