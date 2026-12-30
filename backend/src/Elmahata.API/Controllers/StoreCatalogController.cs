using Elmahata.API.Common;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[AllowAnonymous]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class StoreCatalogController(WebCatalogScope scope, WebCatalogCategories categories, WebCatalogDiscovery discovery,
    StoreCategoryCache categoryCache)
    : ApiControllerBase
{
    [HttpGet("~/api/v1/store/categories")]
    public async Task<ActionResult<IReadOnlyList<WebCategoryDetails>>> Categories(CancellationToken token)
    {
        var version = await scope.PublicCategoryVersionAsync(token);
        if (version.IsFailure) return version.Error.ToResponse();
        return Ok(await categoryCache.GetAsync(version.Value, categories, token));
    }

    [HttpGet("~/api/v1/store/products")]
    public async Task<ActionResult<PagedResult<WebCatalogProduct>>> Products([FromQuery] WebDiscoveryQuery query, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await discovery.SearchAsync(branch.Value, query, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("~/api/v1/store/products/{slug}")]
    public async Task<ActionResult<WebCatalogProductDetail>> Product(string slug, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await discovery.DetailAsync(branch.Value, slug, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("~/api/v1/store/suggestions")]
    public async Task<ActionResult<WebCatalogSuggestions>> Suggestions([FromQuery] WebSuggestionQuery query, CancellationToken token)
    {
        var branch = await scope.PublicAsync(token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var result = await discovery.SuggestionsAsync(branch.Value, query, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
