using Elmahata.API.Security;
using Elmahata.Application.Shipping;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class GovernoratesController(ShippingDirectory directory) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("ShippingCompanies.View")]
    public async Task<ActionResult<IReadOnlyList<GovernorateDetails>>> List(
        [FromQuery] bool includeInactive = false, CancellationToken token = default) =>
        Ok(await directory.ListGovernoratesAsync(includeInactive, token));
}
