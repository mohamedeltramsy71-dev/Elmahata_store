using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Finance;
using Elmahata.Application.Shipping;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[Route("/api/v1/reports/shipping")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShippingReportsController(ShippingReportReader reports, IFinanceReportFiles files,
    IAuthorizationService authorization) : ApiControllerBase
{
    [HttpGet]
    [HttpGet("export/{format:regex(^(xlsx|pdf)$)}")]
    [HttpGet("{format:regex(^print$)}")]
    [HasPermission("Reports.Shipping")]
    public async Task<ActionResult<ShippingReport>> Get([FromQuery] ShippingReportQuery query, [FromRoute] string? format,
        CancellationToken token)
    {
        string? output = format?.ToLowerInvariant();
        if (output is not null)
        {
            string permission = output == "print" ? "Reports.Print" : "Reports.Export";
            if (!(await authorization.AuthorizeAsync(User, resource: null, HasPermissionAttribute.PolicyPrefix + permission)).Succeeded)
            {
                return Forbid();
            }
        }

        var result = await reports.ReadAsync(query, export: output is not null, token);
        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        token.ThrowIfCancellationRequested();
        return output is null ? Ok(result.Value) : ShippingReportFile.Render(this, files, ShippingReportDocument.Create(result.Value), output);
    }
}
