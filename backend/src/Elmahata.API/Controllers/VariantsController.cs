using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>A variant is added under its product and changed here.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VariantsController : ApiControllerBase
{
    private readonly ProductService _products;

    public VariantsController(ProductService products)
    {
        _products = products;
    }

    [HttpPut("{id:int}")]
    [HasPermission("Products.Update")]
    public async Task<ActionResult<VariantDetails>> Update(
        int id,
        UpdateVariantRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _products.UpdateVariantAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
