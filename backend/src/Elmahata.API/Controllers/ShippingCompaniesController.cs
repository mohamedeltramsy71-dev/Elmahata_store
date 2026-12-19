using Elmahata.API.Common;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Application.Shipping;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShippingCompaniesController(ShippingDirectory directory, CarrierStatementReader statements, IFinanceReportFiles files) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("ShippingCompanies.View")]
    public async Task<ActionResult<PagedResult<ShippingCompanyDetails>>> List(
        [FromQuery] ShippingCompanyListQuery query, CancellationToken token) =>
        await directory.ListCompaniesAsync(query, token);

    [HttpGet("{id:int}", Name = nameof(GetShippingCompany))]
    [HasPermission("ShippingCompanies.View")]
    public async Task<ActionResult<ShippingCompanyDetails>> GetShippingCompany(int id, CancellationToken token)
    {
        var result = await directory.GetCompanyAsync(id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/statement")]
    [HasPermission("CarrierStatements.View")]
    public async Task<ActionResult<CarrierStatement>> Statement(int id, [FromQuery] CarrierStatementQuery query,
        CancellationToken token)
    {
        var result = await statements.GetAsync(id, query, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:int}/statement/export/{format:regex(^(xlsx|pdf)$)}")]
    [HasPermission("CarrierStatements.View")]
    [HasPermission("CarrierStatements.Export")]
    public Task<IActionResult> ExportStatement(int id, [FromQuery] CarrierStatementQuery query, string format, CancellationToken token) =>
        StatementFile(id, query, format.ToLowerInvariant(), token);

    [HttpGet("{id:int}/statement/print")]
    [HasPermission("CarrierStatements.View")]
    [HasPermission("Reports.Print")]
    public Task<IActionResult> PrintStatement(int id, [FromQuery] CarrierStatementQuery query, CancellationToken token) =>
        StatementFile(id, query, "print", token);

    private async Task<IActionResult> StatementFile(int id, CarrierStatementQuery query, string format, CancellationToken token)
    {
        var result = await statements.ExportAsync(id, query, token);
        if (result.IsFailure)
        {
            return result.Error.ToResponse();
        }

        token.ThrowIfCancellationRequested();
        return ShippingReportFile.Render(this, files, ShippingReportDocument.Create(result.Value), format);
    }

    [HttpPost]
    [HasPermission("ShippingCompanies.Create")]
    public async Task<ActionResult<ShippingCompanyDetails>> Create(CreateShippingCompanyRequest request, CancellationToken token)
    {
        var result = await directory.CreateAsync(request, token);
        return result.IsSuccess
            ? CreatedAtRoute(nameof(GetShippingCompany), new { id = result.Value.Id }, result.Value)
            : result.Error.ToResponse();
    }

    [HttpPut("{id:int}")]
    [HasPermission("ShippingCompanies.Update")]
    public async Task<ActionResult<ShippingCompanyDetails>> Update(int id, UpdateShippingCompanyRequest request, CancellationToken token)
    {
        var result = await directory.UpdateAsync(id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
