using System.Security.Cryptography;
using System.Text;
using Elmahata.API.Common;
using Elmahata.API.Idempotency;
using Elmahata.API.Security;
using Elmahata.Application.Common;
using Elmahata.Application.Sales;
using Elmahata.Application.Shipping;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Shipping;
using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Controllers;

[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ShippingOrdersController(ShippingDispatchService dispatch, ShippingDeliveryService delivery,
    ShippingRefusalService refusals, ShippingReturnInspectionService inspections, SaleReturnService saleReturns, SaleCancellationService cancellations, ShippingReportReader reports, WebShipmentClosure webClosure) : ApiControllerBase
{
    [HttpGet]
    [HasPermission("ShippingOrders.View")]
    public async Task<ActionResult<PagedResult<ShippingReportRow>>> List([FromQuery] ShippingReportQuery query, CancellationToken token)
    {
        var result = await reports.ListAsync(query, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:long}")]
    [HasPermission("ShippingOrders.View")]
    public async Task<ActionResult<ShippingOrderDetails>> Detail(long id, [FromQuery] int? branchId, CancellationToken token)
    {
        var result = await reports.DetailAsync(id, branchId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/dispatch")]
    [HasPermission("ShippingOrders.Update")]
    public async Task<ActionResult<SaleShipment>> Dispatch(long id, [FromQuery] int? branchId,
        DispatchShippingOrderRequest request, CancellationToken token)
    {
        var result = await dispatch.DispatchAsync(id, branchId, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/deliver")]
    [HasPermission("ShippingOrders.ConfirmCollection")]
    public async Task<ActionResult<SaleShipment>> Deliver(long id, [FromQuery] int? branchId,
        ConfirmShippingDeliveryRequest request, [FromHeader(Name = "Idempotency-Key")] string? key, CancellationToken token)
    {
        var fingerprint = string.IsNullOrWhiteSpace(key)
            ? null
            : Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key.Trim())));
        var result = await delivery.ConfirmAsync(id, branchId, request, fingerprint, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/refuse")]
    [HasPermission("ShippingOrders.Approve")]
    [Idempotent]
    public async Task<ActionResult<ShippingRefusalDetails>> Refuse(long id, [FromQuery] int? branchId,
        RefuseShippingOrderRequest request, CancellationToken token)
    {
        var result = await refusals.RefuseAsync(id, branchId, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/confirm-refusal-costs")]
    [HasPermission("ShippingOrders.Approve")]
    [Idempotent]
    public async Task<ActionResult<ShippingRefusalDetails>> ConfirmRefusalCosts(long id, [FromQuery] int? branchId,
        ShippingRefusalCostsRequest request, CancellationToken token)
    {
        var result = await refusals.ConfirmCostsAsync(id, branchId, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpGet("{id:long}/return-inspection")]
    [HasPermission("ShippingOrders.View")]
    public async Task<ActionResult<ShippingReturnInspection>> ReturnInspection(long id, [FromQuery] int? branchId, CancellationToken token)
    {
        var result = await inspections.GetAsync(id, branchId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/receive-return")]
    [HasPermission("ShippingOrders.Approve")]
    [Idempotent]
    public async Task<ActionResult<ShippingReturnInspection>> ReceiveReturn(long id, [FromQuery] int? branchId, CancellationToken token)
    {
        var result = await inspections.ReceiveAsync(id, branchId, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/inspect-return")]
    [HasPermission("ShippingOrders.Approve")]
    [Idempotent]
    public async Task<ActionResult<ShippingReturnInspection>> InspectReturn(long id, [FromQuery] int? branchId,
        InspectShippingReturnRequest request, CancellationToken token)
    {
        var result = await inspections.InspectAsync(id, branchId, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/assign-refusal-loss")]
    [HasPermission("ShippingOrders.AssignRefusalLoss")]
    [Idempotent]
    public async Task<ActionResult<ShippingReturnInspection>> AssignRefusalLoss(long id, [FromQuery] int? branchId,
        AssignShippingRefusalLossRequest request, CancellationToken token)
    {
        var result = await inspections.AssignLossAsync(id, branchId, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/cancel-web")]
    [HasPermission("ShippingOrders.Approve")]
    [HasPermission("ShippingOrders.CloseWeb")]
    [Idempotent]
    public async Task<ActionResult<ClosedWebShipment>> CancelWeb(long id, [FromQuery] int? branchId,
        CloseWebShipmentRequest request, CancellationToken token)
    {
        var result = await webClosure.CloseAsync(id, branchId, request.Reason, ShippingAction.Cancel, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/confirm-web-return")]
    [HasPermission("ShippingOrders.Approve")]
    [HasPermission("ShippingOrders.CloseWeb")]
    [Idempotent]
    public async Task<ActionResult<ClosedWebShipment>> ConfirmWebReturn(long id, [FromQuery] int? branchId,
        CloseWebShipmentRequest request, CancellationToken token)
    {
        var result = await webClosure.CloseAsync(id, branchId, request.Reason, ShippingAction.ConfirmReturn, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/confirm-return")]
    [HasPermission("ShippingOrders.Approve")]
    [HasPermission("SalesReturns.Create")]
    [Idempotent]
    public async Task<ActionResult<PostedRefusedReturn>> ConfirmReturn(long id, ShippingReturnPostingRequest request,
        CancellationToken token)
    {
        var result = await saleReturns.ConfirmRefusedAsync(id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/return-after-delivery")]
    [HasPermission("ShippingOrders.Approve")]
    [HasPermission("SalesReturns.Create")]
    [Idempotent]
    public async Task<ActionResult<SaleReturnDetails>> ReturnAfterDelivery(long id, SaleReturnRequest request, CancellationToken token)
    {
        var result = await saleReturns.ReturnDeliveredAsync(id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/cancel")]
    [HasPermission("ShippingOrders.Approve")]
    [HasPermission("Invoices.CancelApproved")]
    [Idempotent]
    public async Task<ActionResult<SaleCancellationDetails>> Cancel(long id, CancelSaleRequest request, CancellationToken token)
    {
        var result = await cancellations.CancelShipmentAsync(id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }

    [HttpPost("{id:long}/correct-before-dispatch")]
    [HasPermission("ShippingOrders.Approve")]
    [HasPermission("Invoices.CancelApproved")]
    [HasPermission("SalesReturns.Create")]
    [Idempotent]
    public async Task<ActionResult<SaleReturnDetails>> CorrectBeforeDispatch(long id, ShippingReturnPostingRequest request,
        CancellationToken token)
    {
        var result = await saleReturns.CorrectUnsentAsync(id, request, token);
        return result.IsSuccess ? Ok(result.Value) : result.Error.ToResponse();
    }
}
