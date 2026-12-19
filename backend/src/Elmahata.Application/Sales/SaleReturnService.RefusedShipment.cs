using System.Globalization;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

public sealed partial class SaleReturnService
{
    private static readonly Error RefusedReturnUnavailable = Error.Conflict(
        "لا يمكن اعتماد المرتجع قبل اكتمال الفحص والتكاليف وقرار تحمّلها.", "shipping_return_not_ready");

    public async Task<Result<PostedRefusedReturn>> ConfirmRefusedAsync(long shipmentId, ShippingReturnPostingRequest request,
        CancellationToken token)
    {
        if (shipmentId <= 0 || string.IsNullOrWhiteSpace(request.MachineKey) || string.IsNullOrWhiteSpace(request.Reason)
            || request.Reason.Trim().Length > 300)
        {
            return Result<PostedRefusedReturn>.Failure(Error.Validation("راجع الشحنة وجهاز الكاشير وسبب اعتماد المرتجع."));
        }

        var found = await _shifts.AcquireAsync(Cashier, request.MachineKey, token);
        if (found.IsFailure)
        {
            return Result<PostedRefusedReturn>.Failure(found.Error);
        }

        var shift = found.Value;
        var source = await _context.ShippingOrders.AsNoTracking().Where(row => row.Id == shipmentId && row.BranchId == shift.BranchId)
            .Select(row => new { row.SaleInvoiceId }).SingleOrDefaultAsync(token);
        if (source is null)
        {
            return Result<PostedRefusedReturn>.Failure(Error.NotFound("الشحنة غير موجودة.", "shipping_order_not_found"));
        }

        if (source.SaleInvoiceId is not long invoiceId)
        {
            return Result<PostedRefusedReturn>.Failure(Error.Conflict(
                "اعتماد مرتجع هذه الشحنة يتبع مسار طلب الموقع.", "shipping_return_web_source"));
        }

        var locked = await _locks.AcquireShipmentAsync(invoiceId, shift.BranchId, shipmentId, token);
        if (locked.IsFailure)
        {
            return Result<PostedRefusedReturn>.Failure(locked.Error);
        }

        var invoice = locked.Value;
        var order = await _context.ShippingOrders.SingleAsync(row => row.Id == shipmentId && row.BranchId == shift.BranchId, token);
        var shipmentReturn = await _context.ShipmentReturns.SingleOrDefaultAsync(row =>
            row.ShippingOrderId == shipmentId && row.BranchId == shift.BranchId, token);
        if (order.Status != ShippingStatus.Inspecting || invoice.CustomerId != order.CustomerId ||
            shipmentReturn is not { ReceivedAtUtc: not null, InspectedAtUtc: not null, CostsConfirmedAtUtc: not null,
                LossBearer: { } bearer, OutboundActual: { } outbound, ReturnActual: { } inbound, SaleReturnId: null, WebCorrectionKey: null })
        {
            return Result<PostedRefusedReturn>.Failure(RefusedReturnUnavailable);
        }

        var inspected = await _context.ShipmentReturnLines.Where(row => row.BranchId == shift.BranchId &&
                row.ReturnId == shipmentReturn.Id).OrderBy(row => row.SourceLineNo).ThenBy(row => row.Disposition).ToListAsync(token);
        var reasons = request.Reason.Trim();
        var requestedLines = ReturnLines(invoice, inspected, reasons);
        if (requestedLines is null)
        {
            return Result<PostedRefusedReturn>.Failure(RefusedReturnUnavailable);
        }

        var correction = new ShippingAmounts(order.GoodsNet, order.DeliveryFee, order.PaidAtDispatch, order.CreditOffset)
            .CorrectRefusal(new RefusalCosts(outbound, inbound), bearer);
        var assignment = await _context.ShippingCustomerEffects.AsNoTracking().SingleOrDefaultAsync(row =>
            row.BranchId == shift.BranchId && row.ShippingOrderId == shipmentId && row.Kind == ShippingCustomerEffectKind.CodAssigned, token);
        if ((assignment?.SignedAmount ?? 0m) != -correction.CodReleased)
        {
            return Result<PostedRefusedReturn>.Failure(RefusedReturnUnavailable);
        }

        var now = _clock.UtcNow;
        var at = now < order.LastEventAtUtc ? order.LastEventAtUtc : now;
        if (at < shipmentReturn.InspectedAtUtc.Value)
        {
            at = shipmentReturn.InspectedAtUtc.Value;
        }

        var prepared = await _prepare.PrepareAsync(invoice, new SaleReturnRequest
        {
            InvoiceId = invoice.Id, MachineKey = request.MachineKey, Lines = requestedLines, Reason = reasons,
            RefundDeliveryFee = correction.DeliveryFeeRefund > 0m, DeliveryRefundReason = reasons,
        }, at, exchange: false, token, shipmentCorrection: true);
        if (prepared.IsFailure)
        {
            return Result<PostedRefusedReturn>.Failure(prepared.Error);
        }

        if (prepared.Value.Goods != correction.GoodsRefund || prepared.Value.Delivery != correction.DeliveryFeeRefund)
        {
            return Result<PostedRefusedReturn>.Failure(RefusedReturnUnavailable);
        }

        var receipts = await _refunds.PrepareAsync(request.Refund, token);
        if (receipts.IsFailure)
        {
            return Result<PostedRefusedReturn>.Failure(receipts.Error);
        }

        var campaigns = await _pricing.LockAsync(shift.BranchId, [], invoice.Id, token);
        var balance = await _ledger.LockBalanceAsync(invoice.CustomerId, invoice.BranchId, token);
        if (balance is null && invoice.Total > 0m)
        {
            return Result<PostedRefusedReturn>.Failure(RefusedReturnUnavailable);
        }

        if (balance is not null && at < balance.UpdatedAtUtc)
        {
            at = balance.UpdatedAtUtc;
        }

        decimal refundAmount = request.Refund?.Amount ?? 0m;
        var refundError = RefusalRefundError(balance?.Balance ?? 0m, correction, order.PaidAtDispatch, prepared.Value.Total, refundAmount);
        if (refundError is not null)
        {
            return Result<PostedRefusedReturn>.Failure(refundError);
        }

        if (balance is null && correction.CustomerRefusalCharge > 0m)
        {
            balance = _ledger.CreateBalance(order.CustomerId, order.BranchId);
        }

        var ret = CreateReturn(invoice, shift, prepared.Value, at, reasons);
        var draft = receipts.Value.SingleOrDefault();
        var work = new ReturnWork(invoice, ret, prepared.Value, balance, balance?.Balance ?? 0m, draft, shift, campaigns, null);
        var from = order.Status;
        order.Status = ShippingLifecycle.Transition(from, ShippingAction.ConfirmReturn);
        order.ReturnedAtUtc = at;
        order.LastEventAtUtc = at;
        var confirmed = new ShippingEvent
        {
            BranchId = order.BranchId, ShippingOrderId = shipmentId, EventType = ShippingEventKind.ReturnConfirmed,
            FromStatus = from, ToStatus = order.Status, OccurredAtUtc = at, ActorId = Cashier,
            EventKey = "return-confirmed", Reason = reasons,
        };
        _context.ShippingEvents.Add(confirmed);
        await _context.SaveChangesAsync(token);

        await AppendRefusalEffectAsync(balance, confirmed, ShippingCustomerEffectKind.CodReleased, correction.CodReleased, token);
        var restored = await RestoreAsync(work, token);
        if (restored.IsFailure)
        {
            return Result<PostedRefusedReturn>.Failure(restored.Error);
        }

        await AppendRefusalEffectAsync(balance, confirmed, ShippingCustomerEffectKind.RefusalCharge, correction.CustomerRefusalCharge, token);
        var postings = await _refunds.Money.PrepareBatchAsync(shift, draft is not null
            ? [SalePostingPayments.MoneyLine(draft, CustomerPaymentDirection.Refund)] : [], token);
        if (postings.IsFailure)
        {
            return Result<PostedRefusedReturn>.Failure(postings.Error);
        }

        ret.Number = (await _numbers.NextAsync(ret.BranchId, DocumentType.SaleReturn, token)).Text;
        var refund = await _refunds.WriteAsync(ret, draft, balance, exchangeId: null, postings.Value.SingleOrDefault(), token);
        shipmentReturn.SaleReturnId = ret.Id;
        for (var index = 0; index < inspected.Count; index++)
        {
            inspected[index].SaleReturnLineId = prepared.Value.Lines[index].Entity.Id;
        }

        LogReturn(ret);
        _activity.Add(new ActivityEntry(ActivityActions.ShippingReturnConfirmed, ActivityEntityTypes.ShippingOrder,
            order.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(Cashier, order.BranchId),
            NewValues = new { ReturnId = ret.Id, correction.CodReleased, correction.CustomerRefusalCharge },
        });
        await _context.SaveChangesAsync(token);
        return Result<PostedRefusedReturn>.Success(new(SaleShipment.FromOrder(order), shipmentReturn.Id,
            ToDetails(ret, refund), correction.CodReleased, correction.CustomerRefusalCharge));
    }

    private static SaleReturnLineRequest[]? ReturnLines(SaleInvoice invoice, IReadOnlyList<ShipmentReturnLine> inspected, string reason)
    {
        var original = invoice.Lines.ToDictionary(row => row.Id);
        if (inspected.Count == 0 || inspected.Any(row => row.SaleInvoiceLineId is not long key ||
            !original.TryGetValue(key, out var line) || line.LineNo != row.SourceLineNo || row.SaleReturnLineId != null))
        {
            return null;
        }

        var totals = inspected.GroupBy(row => row.SaleInvoiceLineId!.Value)
            .ToDictionary(group => group.Key, group => group.Sum(row => (long)row.Quantity));
        if (original.Any(row => totals.GetValueOrDefault(row.Key) != row.Value.Quantity))
        {
            return null;
        }

        var lines = new List<SaleReturnLineRequest>();
        foreach (var row in inspected)
        {
            long key = row.SaleInvoiceLineId!.Value;
            var ids = row.ProductUnitIds.ToHashSet();
            var saleUnits = original[key].Units.Where(unit => ids.Contains(unit.ProductUnitId)).Select(unit => unit.Id).ToArray();
            if (saleUnits.Length != row.ProductUnitIds.Length)
            {
                return null;
            }

            lines.Add(new SaleReturnLineRequest
            {
                OriginalSaleLineId = key, Quantity = row.Quantity, Disposition = row.Disposition, Reason = reason,
                ConditionNotes = row.Notes, SaleLineUnitIds = saleUnits,
            });
        }

        return lines.ToArray();
    }

    private static Error? RefusalRefundError(decimal openingBalance, RefusalCorrection correction,
        decimal paid, decimal total, decimal refund)
    {
        const string message = "قيمة الرد تتجاوز المدفوع أو الرصيد الدائن المتاح بعد التسوية.";
        try
        {
            decimal released = CustomerLedgerRules.NextBalance(openingBalance, correction.CodReleased);
            decimal credited = CustomerLedgerRules.NextBalance(released, -total);
            decimal after = CustomerLedgerRules.NextBalance(credited, correction.CustomerRefusalCharge);
            if (refund > paid)
            {
                return Error.Conflict(message, "sale_refund_invalid");
            }

            return SaleRefundWriter.CheckRefund(total, 0m, after, refund);
        }
        catch (ArgumentException)
        {
            return Error.Conflict(message, "sale_refund_invalid");
        }
    }

    private async Task AppendRefusalEffectAsync(CustomerBranchBalance? balance, ShippingEvent source,
        ShippingCustomerEffectKind kind, decimal amount, CancellationToken token)
    {
        if (amount == 0m)
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(balance);
        var effect = new ShippingCustomerEffect
        {
            BranchId = balance.BranchId, CustomerId = balance.CustomerId, ShippingOrderId = source.ShippingOrderId,
            EventId = source.Id, Kind = kind, SignedAmount = amount, CreatedAtUtc = source.OccurredAtUtc, CreatedById = source.ActorId,
        };
        _context.ShippingCustomerEffects.Add(effect);
        _ledger.AppendShippingEffect(balance, effect);
        await _context.SaveChangesAsync(token);
    }
}
