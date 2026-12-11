using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Suppliers;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

/// <summary>Branch-scoped supplier account statements and owner-only adjustments.</summary>
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class SupplierAccountsController : ApiControllerBase
{
    private readonly SupplierAccountReader _reader;
    private readonly SupplierAccountService _accounts;

    public SupplierAccountsController(SupplierAccountReader reader, SupplierAccountService accounts)
    {
        _reader = reader;
        _accounts = accounts;
    }

    [HttpGet("{supplierId:int}/statement")]
    [HasPermission("SupplierAccounts.View")]
    public async Task<ActionResult<SupplierStatementDetails>> Statement(
        int supplierId,
        [FromQuery] SupplierStatementQuery query,
        CancellationToken cancellationToken)
    {
        var result = await _reader.GetStatementAsync(supplierId, query, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost("{supplierId:int}/adjust")]
    [HasPermission("SupplierAccounts.Adjust")]
    [Idempotent]
    public async Task<ActionResult<SupplierEntryItem>> Adjust(
        int supplierId,
        SupplierAccountAdjustmentRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _accounts.AdjustAsync(supplierId, request, cancellationToken);

        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}