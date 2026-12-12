using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Finance;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class WalletsController(WalletService wallets) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("Cashbox.View")]
    public async Task<ActionResult<IReadOnlyList<WalletDetails>>> List([FromQuery] int? branchId,
        [FromQuery] bool includeInactive = false, CancellationToken token = default)
    {
        var result = await wallets.ListAsync(branchId, includeInactive, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Cashbox.ManageAccounts")]
    [Idempotent]
    public async Task<ActionResult<WalletDetails>> Create(CreateWalletRequest request, CancellationToken token)
    {
        var result = await wallets.CreateAsync(request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpPut("{id:long}")]
    [HasPermission("Cashbox.ManageAccounts")]
    public async Task<ActionResult<WalletDetails>> Update(long id, UpdateWalletRequest request, CancellationToken token)
    {
        var result = await wallets.UpdateAsync(id, request, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }
}
