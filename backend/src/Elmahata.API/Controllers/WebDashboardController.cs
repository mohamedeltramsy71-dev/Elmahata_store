using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[HasPermission("WebDashboard.View")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebDashboardController(WebDashboard dashboard) : ApiControllerBase
{
    [HttpGet("~/api/v1/web-admin/dashboard")]
    public async Task<ActionResult<WebDashboardDetails>> Get([FromQuery] int? branchId, CancellationToken token)
    {
        var result = await dashboard.GetAsync(branchId, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
