using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[Route("/api/v1/reports/finance")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class FinanceReportsController(FinanceReportReader reports, FinanceProfitReader profit, FinancePositionReader position,
    IFinanceReportFiles files, IAuthorizationService authorization) : ApiControllerBase
{
    private const string ExcelContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
    private const string PdfContentType = "application/pdf";

    [HttpGet("movements")]
    [HttpGet("movements/export/{format:regex(^(xlsx|pdf)$)}")]
    [HttpGet("movements/{format:regex(^print$)}")]
    [HasPermission("Reports.Finance")]
    public Task<ActionResult<FinanceMovementsReport>> Movements([FromQuery] FinanceMovementsQuery query,
        [FromRoute] string? format, CancellationToken token) =>
        OutputAsync(format, forDocument => reports.MovementsAsync(query, token, forDocument), FinanceReportDocument.From, token);

    [HttpGet("cutover-history")]
    [HttpGet("cutover-history/export/{format:regex(^(xlsx|pdf)$)}")]
    [HttpGet("cutover-history/{format:regex(^print$)}")]
    [HasPermission("Reports.Finance")]
    public Task<ActionResult<FinanceCutoverReport>> CutoverHistory([FromQuery] FinanceCutoverQuery query,
        [FromRoute] string? format, CancellationToken token) =>
        OutputAsync(format, forDocument => reports.CutoverAsync(query, token, forDocument), FinanceReportDocument.From, token);

    [HttpGet("employees")]
    [HttpGet("employees/export/{format:regex(^(xlsx|pdf)$)}")]
    [HttpGet("employees/{format:regex(^print$)}")]
    [HasPermission("Reports.Employees")]
    [HasPermission("Payroll.View")]
    public Task<ActionResult<EmployeeFinanceReport>> Employees([FromQuery] EmployeeFinanceQuery query,
        [FromRoute] string? format, CancellationToken token) =>
        OutputAsync(format, forDocument => reports.EmployeesAsync(query, token, forDocument), FinanceReportDocument.From, token);

    [HttpGet("profit")]
    [HttpGet("profit/export/{format:regex(^(xlsx|pdf)$)}")]
    [HttpGet("profit/{format:regex(^print$)}")]
    [HasPermission("Reports.Finance")]
    [HasPermission("Reports.ViewProfit")]
    public Task<ActionResult<FinanceProfitReport>> Profit([FromQuery] FinanceProfitQuery query,
        [FromRoute] string? format, CancellationToken token) =>
        OutputAsync(format, _ => profit.GetAsync(query, token), FinanceReportDocument.From, token);

    [HttpGet("inventory")]
    [HttpGet("inventory/export/{format:regex(^(xlsx|pdf)$)}")]
    [HttpGet("inventory/{format:regex(^print$)}")]
    [HasPermission("Reports.Finance")]
    [HasPermission("Reports.ViewProfit")]
    public Task<ActionResult<FinanceInventoryReport>> Inventory([FromQuery] int? branchId,
        [FromRoute] string? format, CancellationToken token) =>
        OutputAsync(format, _ => position.InventoryAsync(branchId, token), FinanceReportDocument.From, token);

    [HttpGet("balances")]
    [HttpGet("balances/export/{format:regex(^(xlsx|pdf)$)}")]
    [HttpGet("balances/{format:regex(^print$)}")]
    [HasPermission("Reports.Finance")]
    public Task<ActionResult<FinanceBalanceReport>> Balances([FromQuery] FinanceBalanceQuery query,
        [FromRoute] string? format, CancellationToken token) =>
        OutputAsync(format, _ => position.BalancesAsync(query, token), FinanceReportDocument.From, token);

    private async Task<ActionResult<T>> OutputAsync<T>(string? format, Func<bool, Task<Result<T>>> read,
        Func<T, FinanceReportDocument> toDocument, CancellationToken token) where T : notnull
    {
        string? output = format?.ToLowerInvariant();
        if (output is not null)
        {
            string permission = output == "print" ? "Reports.Print" : "Reports.Export";
            var access = await authorization.AuthorizeAsync(User, resource: null, HasPermissionAttribute.PolicyPrefix + permission);
            if (!access.Succeeded)
            {
                return Forbid();
            }
        }

        var result = await read(output is not null);
        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        if (output is null)
        {
            return result.Value;
        }

        token.ThrowIfCancellationRequested();
        var document = toDocument(result.Value);
        if (output == "print")
        {
            Response.Headers.ContentDisposition = "inline";
            return File(files.Pdf(document), PdfContentType);
        }

        return output == "xlsx"
            ? File(files.Excel(document), ExcelContentType, document.Name + ".xlsx")
            : File(files.Pdf(document), PdfContentType, document.Name + ".pdf");
    }
}
