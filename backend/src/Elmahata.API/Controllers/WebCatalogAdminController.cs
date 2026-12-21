using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebCatalogAdminController(WebCatalogScope scope, WebCatalogCategories categories, WebCatalogListings listings)
    : ApiControllerBase
{
    private const string CategoriesPath = "~/api/v1/web-admin/categories";
    private const string ProductsPath = "~/api/v1/web-admin/products";

    [HttpGet(CategoriesPath)]
    [HasPermission("WebCategories.View")]
    public async Task<ActionResult<IReadOnlyList<WebCategoryDetails>>> Categories([FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsSuccess ? Ok(await categories.ListAsync(branch.Value, publicOnly: false, token)) : branch.Error.ToResponse();
    }

    [HttpPost(CategoriesPath)]
    [HasPermission("WebCategories.Create")]
    public Task<ActionResult<WebCategoryDetails>> CreateCategory(WebCategoryRequest request, [FromQuery] int? branchId,
        CancellationToken token) => WriteAsync(branchId, branch => categories.SaveAsync(branch, null, request, token), token);

    [HttpPut(CategoriesPath + "/{id:long}")]
    [HasPermission("WebCategories.Update")]
    public Task<ActionResult<WebCategoryDetails>> UpdateCategory(long id, WebCategoryRequest request, [FromQuery] int? branchId,
        CancellationToken token) => WriteAsync(branchId, branch => categories.SaveAsync(branch, id, request, token), token);

    [HttpPost(CategoriesPath + "/{id:long}/activate")]
    [HasPermission("WebCategories.Update")]
    public Task<IActionResult> ActivateCategory(long id, [FromQuery] int? branchId, CancellationToken token) =>
        ChangeAsync(branchId, branch => categories.SetActiveAsync(branch, id, true, token), token);

    [HttpDelete(CategoriesPath + "/{id:long}")]
    [HasPermission("WebCategories.Delete")]
    public Task<IActionResult> DisableCategory(long id, [FromQuery] int? branchId, CancellationToken token) =>
        ChangeAsync(branchId, branch => categories.SetActiveAsync(branch, id, false, token), token);

    [HttpGet(ProductsPath)]
    [HasPermission("WebProducts.View")]
    public async Task<ActionResult<PagedResult<WebListingDetails>>> Products([FromQuery] WebCatalogPage page,
        [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsSuccess ? await listings.ListAsync(branch.Value, page, token) : branch.Error.ToResponse();
    }

    [HttpGet(ProductsPath + "/candidates")]
    [HasPermission("WebProducts.View")]
    public async Task<ActionResult<PagedResult<WebPublicationCandidate>>> Candidates([FromQuery] WebCatalogPage page,
        [FromQuery] int? branchId, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        return branch.IsSuccess ? await listings.CandidatesAsync(branch.Value, page, token) : branch.Error.ToResponse();
    }

    [HttpPost(ProductsPath)]
    [HasPermission("WebProducts.Create")]
    public Task<ActionResult<WebListingDetails>> CreateListing(WebListingRequest request, [FromQuery] int? branchId,
        CancellationToken token) => WriteAsync(branchId, branch => listings.SaveAsync(branch, null, request, token), token);

    [HttpPut(ProductsPath + "/{id:long}")]
    [HasPermission("WebProducts.Update")]
    public Task<ActionResult<WebListingDetails>> UpdateListing(long id, WebListingRequest request, [FromQuery] int? branchId,
        CancellationToken token) => WriteAsync(branchId, branch => listings.SaveAsync(branch, id, request, token), token);

    [HttpPost(ProductsPath + "/{id:long}/publish")]
    [HasPermission("WebProducts.Update")]
    public Task<IActionResult> PublishListing(long id, [FromQuery] int? branchId, CancellationToken token) =>
        ChangeAsync(branchId, branch => listings.PublishAsync(branch, id, true, token), token);

    [HttpDelete(ProductsPath + "/{id:long}")]
    [HasPermission("WebProducts.Delete")]
    public Task<IActionResult> HideListing(long id, [FromQuery] int? branchId, CancellationToken token) =>
        ChangeAsync(branchId, branch => listings.PublishAsync(branch, id, false, token), token);

    private async Task<ActionResult<T>> WriteAsync<T>(int? branchId, Func<int, Task<Result<T>>> write, CancellationToken token)
        where T : notnull
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure)
        {
            return branch.Error.ToResponse();
        }

        var result = await write(branch.Value);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    private async Task<IActionResult> ChangeAsync(int? branchId, Func<int, Task<Result>> write, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure)
        {
            return branch.Error.ToResponse();
        }

        var result = await write(branch.Value);
        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }
}
