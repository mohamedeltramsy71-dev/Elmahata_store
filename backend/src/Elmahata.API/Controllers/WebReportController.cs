using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[HasPermission("WebReports.View")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WebReportController(WebCatalogScope scope, WebReportReader reports) : ApiControllerBase
{
    private const string Path = "~/api/v1/web-admin/reports";

    [HttpGet(Path + "/summary")]
    public async Task<ActionResult<WebStoreReport>> Summary(int? branchId, [FromQuery] WebReportQuery request, CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var report = await reports.SummaryAsync(branch.Value, request, token);
        return report.IsSuccess ? Ok(report.Value) : report.Error.ToResponse();
    }

    [HttpGet(Path + "/movement")]
    public async Task<ActionResult<PagedResult<WebShipmentMovement>>> Movement(int? branchId, [FromQuery] WebReportPageQuery request,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var report = await reports.MovementAsync(branch.Value, request, token);
        return report.IsSuccess ? Ok(report.Value) : report.Error.ToResponse();
    }

    [HttpGet(Path + "/returns")]
    public async Task<ActionResult<PagedResult<WebReturnMovement>>> Returns(int? branchId, [FromQuery] WebReportPageQuery request,
        CancellationToken token)
    {
        var branch = await scope.AdminAsync(branchId, token);
        if (branch.IsFailure) return branch.Error.ToResponse();
        var report = await reports.ReturnsAsync(branch.Value, request, token);
        return report.IsSuccess ? Ok(report.Value) : report.Error.ToResponse();
    }
}
