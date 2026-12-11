using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Purchasing;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Supplier balances and purchasing/returns summary reports.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SupplierReportsController : ApiControllerBase
{
    private readonly SupplierReportReader _reports;

    public SupplierReportsController(SupplierReportReader reports)
    {
        _reports = reports;
    }

    [HttpGet("balances")]
    [HasPermission("Reports.Suppliers")]
    public async Task<ActionResult<SupplierBalancesReport>> Balances(
        [FromQuery] SupplierBalancesReportQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reports.GetBalancesAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpGet("purchases")]
    [HasPermission("Reports.Suppliers")]
    public async Task<ActionResult<PurchasesReport>> Purchases(
        [FromQuery] PurchasesReportQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reports.GetPurchasesAsync(query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}