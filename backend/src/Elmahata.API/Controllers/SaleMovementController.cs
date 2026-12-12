using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Sales;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SaleMovementController(SaleMovementReader reader) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("Reports.View")]
    [HasPermission("Reports.ViewProfit")]
    [HasPermission("Products.ViewCost")]
    public async Task<ActionResult<IReadOnlyList<SaleMovementRow>>> Get(
        [FromQuery] SaleMovementQuery request, CancellationToken cancellationToken)
    {
        var result = await reader.GetAsync(request, cancellationToken);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
