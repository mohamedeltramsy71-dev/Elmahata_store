using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>The category tree, shared by every branch.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CategoriesController : ApiControllerBase
{
    private readonly CategoryService _categories;
    private readonly CategoryReader _reader;

    public CategoriesController(CategoryService categories, CategoryReader reader)
    {
        _categories = categories;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Categories.View")]
    public async Task<ActionResult<IReadOnlyList<CategoryNode>>> Tree(
        CancellationToken cancellationToken) =>
        Ok(await _reader.TreeAsync(cancellationToken));

    [HttpPost]
    [HasPermission("Categories.Create")]
    public async Task<ActionResult<CategoryDetails>> Create(
        CreateCategoryRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _categories.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("Categories.Update")]
    public async Task<ActionResult<CategoryDetails>> Update(
        int id,
        UpdateCategoryRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _categories.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}")]
    [HasPermission("Categories.Delete")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _categories.DeleteAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }
}
