using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Finance;
using Elmahata.Application.Promotions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[Route("/api/v1/reports/promotions")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PromotionReportsController(PromotionReportReader reports, IFinanceReportFiles files,
    IAuthorizationService authorization) : ApiControllerBase
{
    [HttpGet]
    [HttpGet("export/{format:regex(^(xlsx|pdf)$)}")]
    [HttpGet("{format:regex(^print$)}")]
    [HasPermission("Reports.Promotions")]
    public async Task<ActionResult<PromotionReport>> Get([FromQuery] PromotionReportQuery query, [FromRoute] string? format,
        CancellationToken token)
    {
        string? output = format?.ToLowerInvariant();
        if (output is not null)
        {
            string permission = output == "print" ? "Reports.Print" : "Reports.Export";
            if (!(await authorization.AuthorizeAsync(User, resource: null, HasPermissionAttribute.PolicyPrefix + permission)).Succeeded)
                return Forbid();
        }

        var result = await reports.ReadAsync(query, export: output is not null, token);
        if (result.IsFailure) return result.Error.ToResponse();
        if (output is null) return result.Value;

        var document = PromotionReportDocument.Create(result.Value);
        token.ThrowIfCancellationRequested();
        if (output == "print")
        {
            Response.Headers.ContentDisposition = "inline";
            return File(files.Pdf(document), "application/pdf");
        }

        return output == "xlsx"
            ? File(files.Excel(document), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", document.Name + ".xlsx")
            : File(files.Pdf(document), "application/pdf", document.Name + ".pdf");
    }
}
