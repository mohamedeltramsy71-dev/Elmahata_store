using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Finance;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class CashboxController(CashboxService cashbox, FinanceActivationService activation) : ApiControllerBase
{
    [HttpGet("branches/{branchId:int:min(1)}/activation")]
    [HasPermission("Cashbox.Activate")]
    public async Task<ActionResult<FinanceActivationStatus>> Activation(int branchId, CancellationToken token)
    {
        var result = await activation.StatusAsync(branchId, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPut("branches/{branchId:int:min(1)}/activation")]
    [HasPermission("Cashbox.Activate")]
    public async Task<ActionResult<FinanceActivationStatus>> Activate(int branchId, FinanceActivationRequest request, CancellationToken token)
    {
        var result = await activation.ActivateBranchAsync(branchId, request, token);
        return result.IsSuccess ? CreatedAtAction(nameof(Activation), new { branchId }, result.Value) : result.Error.ToResponse();
    }

    [HttpGet("drawers")]
    [HasPermission("Cashbox.View")]
    public async Task<ActionResult<IReadOnlyList<CashboxDrawer>>> Drawers([FromQuery] int? branchId, CancellationToken token)
    {
        var result = await cashbox.ListDrawersAsync(branchId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("accounts/{id:long}/statement")]
    [HasPermission("Cashbox.View")]
    public async Task<ActionResult<CashboxStatement>> Statement(long id, [FromQuery] CashboxStatementQuery query, CancellationToken token)
    {
        var result = await cashbox.StatementAsync(id, query, token);
        return result.IsSuccess ? result.Value : result.Error.ToResponse();
    }

    [HttpPost("deposits")]
    [HasPermission("Cashbox.Create")]
    [Idempotent]
    public Task<ActionResult<CashboxMovement>> Deposit(CashboxMovementRequest request, CancellationToken token) =>
        MoveAsync(request, withdrawal: false, token);

    [HttpPost("withdrawals")]
    [HasPermission("Cashbox.Create")]
    [Idempotent]
    public Task<ActionResult<CashboxMovement>> Withdraw(CashboxMovementRequest request, CancellationToken token) =>
        MoveAsync(request, withdrawal: true, token);

    [HttpPost("transfers")]
    [HasPermission("Cashbox.Transfer")]
    [Idempotent]
    public async Task<ActionResult<CashboxTransfer>> Transfer(CashboxTransferRequest request, CancellationToken token)
    {
        var result = await cashbox.TransferAsync(request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpPost("transactions/{id:long}/reverse")]
    [HasPermission("Cashbox.Reverse")]
    [Idempotent]
    public Task<ActionResult<CashboxReversal>> Reverse(long id, CashboxReversalRequest request, CancellationToken token) =>
        ReverseAsync(id, request, feeOnly: false, token);

    [HttpPost("transactions/{id:long}/fee-refund")]
    [HasPermission("Cashbox.Reverse")]
    [Idempotent]
    public Task<ActionResult<CashboxReversal>> RefundFee(long id, CashboxReversalRequest request, CancellationToken token) =>
        ReverseAsync(id, request, feeOnly: true, token);

    private async Task<ActionResult<CashboxReversal>> ReverseAsync(long id, CashboxReversalRequest request, bool feeOnly,
        CancellationToken token)
    {
        var result = await cashbox.ReverseAsync(id, request, feeOnly, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    private async Task<ActionResult<CashboxMovement>> MoveAsync(CashboxMovementRequest request, bool withdrawal, CancellationToken token)
    {
        var result = await cashbox.MoveAsync(request, withdrawal, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }
}
