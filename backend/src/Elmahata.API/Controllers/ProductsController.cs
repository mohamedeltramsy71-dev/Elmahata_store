using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Products and their variants. Nothing is deleted, only deactivated.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ProductsController : ApiControllerBase
{
    private readonly ProductService _products;
    private readonly ProductReader _reader;

    public ProductsController(ProductService products, ProductReader reader)
    {
        _products = products;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("Products.View")]
    public async Task<ActionResult<PagedResult<ProductListItem>>> List(
        [FromQuery] ProductListQuery query,
        CancellationToken cancellationToken) =>
        await _reader.ListAsync(query, cancellationToken);

    [HttpGet("{id:int}")]
    [HasPermission("Products.View")]
    public async Task<ActionResult<ProductDetails>> Get(int id, CancellationToken cancellationToken)
    {
        var details = await _reader.GetAsync(id, cancellationToken);

        return details is null ? ProductErrors.NotFound.ToResponse() : details;
    }

    [HttpPost]
    [HasPermission("Products.Create")]
    public async Task<ActionResult<ProductDetails>> Create(
        CreateProductRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _products.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("Products.Update")]
    public async Task<ActionResult<ProductDetails>> Update(
        int id,
        UpdateProductRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _products.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPut("{id:int}/options")]
    [HasPermission("Products.Update")]
    public async Task<ActionResult<ProductDetails>> UpdateOptions(
        int id,
        UpdateProductOptionsRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _products.UpdateOptionsAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/variants")]
    [HasPermission("Products.Create")]
    public async Task<ActionResult<VariantDetails>> CreateVariant(
        int id,
        CreateVariantRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _products.CreateVariantAsync(id, request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
    }
}
