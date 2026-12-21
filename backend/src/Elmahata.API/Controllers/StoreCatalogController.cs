using Elmahata.API.Common;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoreCatalogController(WebCatalogScope scope, WebCatalogCategories categories, WebCatalogListings listings)
    : ApiControllerBase
{
    [HttpGet("~/api/v1/store/categories")]
    public async Task<ActionResult<IReadOnlyList<WebCategoryDetails>>> Categories(CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        return branch.IsSuccess ? Ok(await categories.ListAsync(branch.Value, publicOnly: true, token)) : branch.Error.ToResponse();
    }

    [HttpGet("~/api/v1/store/products")]
    public async Task<ActionResult<PagedResult<WebCatalogProduct>>> Products([FromQuery] WebCatalogPage page, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        return branch.IsSuccess ? await listings.PublishedAsync(branch.Value, page, token) : branch.Error.ToResponse();
    }
}
