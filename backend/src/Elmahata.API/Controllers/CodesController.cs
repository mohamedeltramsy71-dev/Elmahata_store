using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Catalog;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>A code is switched off and never deleted.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CodesController : ApiControllerBase
{
    private readonly ProductCodeService _codes;

    public CodesController(ProductCodeService codes)
    {
        _codes = codes;
    }

    [HttpPost("{id:int}/deactivate")]
    [HasPermission("Products.Update")]
    public async Task<ActionResult<ProductCodeDetails>> Deactivate(int id, CancellationToken cancellationToken)
    {
        var result = await _codes.DeactivateAsync(id, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
