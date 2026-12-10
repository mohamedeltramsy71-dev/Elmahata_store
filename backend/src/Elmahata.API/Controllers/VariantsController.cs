using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>A variant is added under its product and changed here.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VariantsController : ApiControllerBase
{
    private readonly ProductService _products;
    private readonly ProductCodeService _codes;
    private readonly VariantLookupReader _lookup;
    private readonly VariantLabelReader _labels;

    public VariantsController(ProductService products, ProductCodeService codes, VariantLookupReader lookup, VariantLabelReader labels)
    {
        _products = products;
        _codes = codes;
        _lookup = lookup;
        _labels = labels;
    }

    /// <summary>What the scanner reads: the variant of an active code. A code that is off or unknown is not found.</summary>
    [HttpGet("lookup")]
    [HasPermission("Products.View")]
    public async Task<ActionResult<VariantSearchItem>> Lookup(
        [FromQuery] VariantLookupQuery query,
        CancellationToken cancellationToken)
    {
        var item = await _lookup.LookupAsync(query.Code, cancellationToken);

        return item is null ? ProductCodeErrors.LookupNotFound.ToResponse() : item;
    }

    /// <summary>Active variants of active products, found by the words of their names.</summary>
    [HttpGet("search")]
    [HasPermission("Products.View")]
    public async Task<ActionResult<PagedResult<VariantSearchItem>>> Search(
        [FromQuery] VariantSearchQuery query,
        CancellationToken cancellationToken) =>
        await _lookup.SearchAsync(query, cancellationToken);

    /// <summary>What a barcode label shows, repeated once for each copy asked for.</summary>
    [HttpGet("{id:int}/label-data")]
    [HasPermission("Products.Print")]
    public async Task<ActionResult<VariantLabelData>> LabelData(
        int id,
        [FromQuery] int copies = 1,
        CancellationToken cancellationToken = default)
    {
        var result = await _labels.GetAsync(id, copies, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/codes")]
    [HasPermission("Products.Update")]
    public async Task<ActionResult<ProductCodeDetails>> AddCode(
        int id,
        AddProductCodeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _codes.AddAsync(id, request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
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
