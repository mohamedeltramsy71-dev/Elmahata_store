using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Finance;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PayrollController(PayrollService payroll, PayrollPaymentService payments) : ApiControllerBase
{
    [HttpGet("preview")]
    [HasPermission("Payroll.View")]
    public async Task<ActionResult<PayrollPreviewDetails>> Preview([FromQuery] PayrollMonthRequest request, CancellationToken token)
    {
        var result = await payroll.PreviewAsync(request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost]
    [HasPermission("Payroll.Approve")]
    [Idempotent]
    public async Task<ActionResult<PayrollApprovalReceipt>> Approve(PayrollMonthRequest request, CancellationToken token)
    {
        var result = await payroll.ApproveAsync(request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:long}")]
    [HasPermission("Payroll.View")]
    public async Task<ActionResult<PayrollDetails>> Find(long id, CancellationToken token)
    {
        var result = await payroll.FindAsync(id, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/payments")]
    [HasPermission("Payroll.Pay")]
    [Idempotent]
    public async Task<ActionResult<PayrollPaymentReceipt>> Pay(long id, PayrollPaymentRequest request, CancellationToken token)
    {
        var result = await payments.PayAsync(id, request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/payments/{paymentId:long}/reverse")]
    [HasPermission("Payroll.ReversePayment")]
    [Idempotent]
    public async Task<ActionResult<PayrollPaymentReceipt>> ReversePayment(long id, long paymentId,
        ReversePayrollPaymentRequest request, CancellationToken token)
    {
        var result = await payments.ReverseAsync(id, paymentId, request, token);
        return result.IsSuccess ? StatusCode(StatusCodes.Status201Created, result.Value) : result.Error.ToResponse();
    }
}
