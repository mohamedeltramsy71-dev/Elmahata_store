using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Product brands, shared by every branch.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BrandsController : ApiControllerBase
{
    private readonly BrandService _brands;
    private readonly BrandReader _reader;

    public BrandsController(BrandService brands, BrandReader reader)
    {
        _brands = brands;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Brands.View")]
    public async Task<ActionResult<PagedResult<BrandDetails>>> List(
        [FromQuery] BrandListQuery query,
        CancellationToken cancellationToken) =>
        await _reader.ListAsync(query, cancellationToken);

    [HttpPost]
    [HasPermission("Brands.Create")]
    public async Task<ActionResult<BrandDetails>> Create(
        CreateBrandRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _brands.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("Brands.Update")]
    public async Task<ActionResult<BrandDetails>> Update(
        int id,
        UpdateBrandRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _brands.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpDelete("{id:int}")]
    [HasPermission("Brands.Delete")]
    public async Task<IActionResult> Delete(int id, CancellationToken cancellationToken)
    {
        var result = await _brands.DeleteAsync(id, cancellationToken);

        return result.IsSuccess ? NoContent() : result.Error.ToResponse();
    }
}
