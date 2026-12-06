using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>What variants differ by. Attributes and values are deactivated, never deleted.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VariantAttributesController : ApiControllerBase
{
    private readonly VariantAttributeService _attributes;
    private readonly VariantAttributeReader _reader;

    public VariantAttributesController(VariantAttributeService attributes, VariantAttributeReader reader)
    {
        _attributes = attributes;
        _reader = reader;
    }

    [HttpGet]
    [HasPermission("VariantAttributes.View")]
    public async Task<ActionResult<PagedResult<VariantAttributeDetails>>> List(
        [FromQuery] VariantAttributeListQuery query,
        CancellationToken cancellationToken) =>
        await _reader.ListAsync(query, cancellationToken);

    [HttpPost]
    [HasPermission("VariantAttributes.Manage")]
    public async Task<ActionResult<VariantAttributeDetails>> Create(
        CreateVariantAttributeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _attributes.CreateAsync(request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("VariantAttributes.Manage")]
    public async Task<ActionResult<VariantAttributeDetails>> Update(
        int id,
        UpdateVariantAttributeRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _attributes.UpdateAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost("{id:int}/values")]
    [HasPermission("VariantAttributes.Manage")]
    public async Task<ActionResult<VariantAttributeValueDetails>> AddValue(
        int id,
        CreateVariantAttributeValueRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _attributes.AddValueAsync(id, request, cancellationToken);

        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : result.Error.ToResponse();
    }

    // A value has its own address, outside the address of the attributes.
    [HttpPut("~/api/v1/variant-attribute-values/{id:int}")]
    [HasPermission("VariantAttributes.Manage")]
    public async Task<ActionResult<VariantAttributeValueDetails>> UpdateValue(
        int id,
        UpdateVariantAttributeValueRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _attributes.UpdateValueAsync(id, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
