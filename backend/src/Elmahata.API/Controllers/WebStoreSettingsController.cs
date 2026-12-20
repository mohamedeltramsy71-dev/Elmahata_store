using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[Authorize(Policy = SecurityRegistration.WebStoreOwner)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebStoreSettingsController(WebStoreConfiguration settings) : ApiControllerBase
{
    private const string BranchSettings = "~/api/v1/web-admin/settings/branches/{branchId:int}";

    [HttpGet(BranchSettings)]
    [HasPermission("Settings.View")]
    public async Task<ActionResult<WebSettingsDetails>> Get(int branchId, CancellationToken token)
    {
        var result = await settings.GetAsync(branchId, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPut(BranchSettings)]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<WebSettingsDetails>> Update(int branchId, WebSettingsRequest request, CancellationToken token)
    {
        var result = await settings.SetAsync(branchId, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet(BranchSettings + "/delivery-routes")]
    [HasPermission("Settings.View")]
    public async Task<ActionResult<IReadOnlyList<WebRouteDetails>>> ListRoutes(int branchId, CancellationToken token)
    {
        var result = await settings.RoutesAsync(branchId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPut(BranchSettings + "/delivery-routes/{governorateId:int}")]
    [HasPermission("Settings.Update")]
    public async Task<ActionResult<WebRouteDetails>> UpdateRoute(int branchId, int governorateId, WebRouteRequest request,
        CancellationToken token)
    {
        var result = await settings.SetRouteAsync(branchId, governorateId, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
