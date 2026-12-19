using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Customers;
using Elmahata.Application.Finance;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

public sealed class SaleCancellationService
{
    private static readonly Error FinancialMismatch = Error.Conflict(
        "راجع سندات وقيد الفاتورة قبل الإلغاء.", "sale_cancellation_payment_mismatch");

    private readonly IAppDbContext _context;
    private readonly ICurrentUser _user;
    private readonly IClock _clock;
    private readonly IActivityLogger _activity;
    private readonly SaleShiftResolver _shifts;
    private readonly SaleCorrectionLocks _locks;
    private readonly SaleReturnPreparation _prepare;
    private readonly SaleReturnStockWriter _stock;
    private readonly CustomerLedgerWriter _ledger;
    private readonly SaleRefundWriter _refunds;
    private readonly CashierPromotionPricing _pricing;

    public SaleCancellationService(
        IAppDbContext context, ICurrentUser user, IClock clock, IActivityLogger activity, SaleShiftResolver shifts,
        SaleCorrectionLocks locks, SaleReturnPreparation prepare, SaleReturnStockWriter stock,
        CustomerLedgerWriter ledger, SaleRefundWriter refunds, CashierPromotionPricing pricing)
    {
        _context = context;
        _user = user;
        _clock = clock;
        _activity = activity;
        _shifts = shifts;
        _locks = locks;
        _prepare = prepare;
        _stock = stock;
        _ledger = ledger;
        _refunds = refunds;
        _pricing = pricing;
    }

    public Task<Result<SaleCancellationDetails>> CancelAsync(long id, CancelSaleRequest request, CancellationToken cancellationToken) =>
        CancelCoreAsync(id, null, request, cancellationToken);

    public Task<Result<SaleCancellationDetails>> CancelShipmentAsync(long shipmentId, CancelSaleRequest request, CancellationToken token) =>
        CancelCoreAsync(null, shipmentId, request, token);

    private async Task<Result<SaleCancellationDetails>> CancelCoreAsync(long? invoiceId, long? shipmentId,
        CancelSaleRequest request, CancellationToken cancellationToken)
    {
        string reason = request.Reason.Trim();
        if (reason.Length == 0)
        {
            return Fail(Error.Validation("اكتب سبب إلغاء الفاتورة."));
        }

        int cashier = _user.UserId ?? throw new InvalidOperationException("A cashier must be signed in.");
        var shift = await _shifts.AcquireAsync(cashier, request.MachineKey, cancellationToken);
        if (shift.IsFailure)
        {
            return Fail(shift.Error);
        }

        var branchId = shift.Value.BranchId;
        if (shipmentId is long orderId)
        {
            invoiceId = await _context.ShippingOrders.AsNoTracking()
                .Where(row => row.BranchId == branchId && row.Id == orderId)
                .Select(row => row.SaleInvoiceId).SingleOrDefaultAsync(cancellationToken);
        }

        if (invoiceId is not long id)
        {
            return Fail(Error.NotFound("فاتورة شحنة الكاشير غير موجودة.", "shipping_order_not_found"));
        }

        var locked = shipmentId is long expectedShipment
            ? await _locks.AcquireShipmentAsync(id, branchId, expectedShipment, cancellationToken)
            : await _locks.AcquireAsync(id, branchId, [], cancellationToken);
        if (locked.IsFailure)
        {
            return Fail(locked.Error);
        }

        var invoice = locked.Value;
        var order = shipmentId is long selectedShipment
            ? await _context.ShippingOrders.SingleAsync(row => row.BranchId == branchId && row.Id == selectedShipment, cancellationToken)
            : null;
        if (order is not null && (order.Status != ShippingStatus.Ready || order.CustomerId != invoice.CustomerId ||
            !await ShippingSaleCorrection.HasMatchingAssignmentAsync(_context, order, cancellationToken)))
        {
            return Fail(Error.Conflict("إلغاء الشحنة متاح قبل الإرسال فقط.", "shipping_cancellation_unavailable"));
        }

        if (invoice.ShiftId != shift.Value.Id)
        {
            return Fail(Error.Conflict("إلغاء الفاتورة يتطلب وردية البيع الأصلية المفتوحة.", "sale_cancel_original_shift_required"));
        }

        if (await _context.SaleReturns.AnyAsync(ret => ret.OriginalInvoiceId == id, cancellationToken)
            || await _context.Exchanges.AnyAsync(exchange => exchange.ReplacementInvoiceId == id, cancellationToken))
        {
            return Fail(Error.Conflict("الفاتورة مرتبطة بمرتجع أو استبدال.", "sale_cancel_has_corrections"));
        }

        var prepared = await _prepare.PrepareCancellationAsync(invoice, reason, cancellationToken);
        if (prepared.IsFailure)
        {
            return Fail(prepared.Error);
        }

        var receipts = await _context.CustomerPayments.AsNoTracking()
            .Where(payment => payment.InvoiceId == id && payment.Purpose == CustomerPaymentPurpose.InvoiceReceipt)
            .OrderBy(payment => payment.Id).ToListAsync(cancellationToken);
        if (receipts.Sum(payment => payment.Amount) != invoice.PaidAtPosting
            || receipts.Any(payment => payment.CustomerId != invoice.CustomerId || payment.ShiftId != invoice.ShiftId))
        {
            return Fail(FinancialMismatch);
        }

        var walletIds = receipts.Where(receipt => receipt.PaymentMethodKindSnapshot == PaymentMethodKind.Wallet)
            .Select(receipt => receipt.Id).ToHashSet();
        var wallet = new Dictionary<long, CancelPaymentReference>();
        foreach (var reference in request.WalletRefunds ?? [])
        {
            if (reference is null || string.IsNullOrWhiteSpace(reference.WalletReference)
                || !wallet.TryAdd(reference.PaymentId, reference))
            {
                return Fail(Error.Validation("راجع مراجع رد عمليات المحفظة."));
            }
        }

        if (receipts.Count > 0 && !request.ConfirmRefund || !walletIds.SetEquals(wallet.Keys))
        {
            return Fail(Error.Validation("أكد رد كل المدفوعات وسجّل مرجع رد كل عملية محفظة.", "sale_cancel_refund_confirmation"));
        }

        await _pricing.LockAsync(invoice.BranchId, [], invoice.Id, cancellationToken);
        var balance = await _ledger.LockBalanceAsync(invoice.CustomerId, invoice.BranchId, cancellationToken);
        long[] paymentIds = [.. receipts.Select(payment => payment.Id)];
        if (paymentIds.Length > 0 && await _context.CustomerPayments.AnyAsync(payment => payment.ReversalOfPaymentId != null
            && paymentIds.Contains(payment.ReversalOfPaymentId.Value), cancellationToken))
        {
            return Fail(FinancialMismatch);
        }

        CustomerEntry? saleEntry = null;
        var paymentEntries = new Dictionary<long, CustomerEntry>();
        if (invoice.CustomerId is int customerId && invoice.Total > 0m)
        {
            saleEntry = await _context.CustomerEntries.AsNoTracking()
                .SingleOrDefaultAsync(entry => entry.SaleInvoiceId == id && entry.CustomerId == customerId, cancellationToken);
            paymentEntries = await _context.CustomerEntries.AsNoTracking()
                .Where(entry => entry.CustomerId == customerId && entry.BranchId == invoice.BranchId
                    && entry.PaymentId != null && paymentIds.Contains(entry.PaymentId.Value))
                .ToDictionaryAsync(entry => entry.PaymentId!.Value, cancellationToken);
            if (balance is null || saleEntry?.SignedAmount != invoice.Total
                || receipts.Any(receipt => !paymentEntries.TryGetValue(receipt.Id, out var entry) || entry.SignedAmount != -receipt.Amount))
            {
                return Fail(FinancialMismatch);
            }

            try
            {
                decimal released = CustomerLedgerRules.NextBalance(balance.Balance, order?.CodExpected ?? 0m);
                decimal next = CustomerLedgerRules.NextBalance(released, -invoice.Total);
                foreach (var receipt in receipts)
                {
                    next = CustomerLedgerRules.NextBalance(next, receipt.Amount);
                }
            }
            catch (ArgumentOutOfRangeException)
            {
                return Fail(FinancialMismatch);
            }
        }

        var at = _clock.UtcNow;
        if (order is not null && order.LastEventAtUtc > at)
        {
            at = order.LastEventAtUtc;
        }

        if (order is not null && balance is not null && balance.UpdatedAtUtc > at)
        {
            at = balance.UpdatedAtUtc;
        }

        var cancellation = new SaleCancellation
        {
            SaleInvoiceId = invoice.Id,
            BranchId = invoice.BranchId,
            ShiftId = invoice.ShiftId,
            CancelledAtUtc = at,
            CancelledById = cashier,
            Reason = reason,
        };
        if (order is not null)
        {
            await ShippingSaleCorrection.CancelAsync(_context, _ledger, _activity, order, balance, at, cashier, reason, cancellationToken);
        }

        _context.SaleCancellations.Add(cancellation);

        var moved = await _stock.RestoreAsync(invoice.BranchId, invoice.ShiftId, DocumentType.SaleInvoice,
            invoice.Id, prepared.Value, reason, cancellationToken);
        if (moved.IsFailure)
        {
            return Fail(moved.Error);
        }

        var moneyLines = receipts.Select(r => new PaymentMoneyPosting.Line(r.PaymentMethodKindSnapshot,
            r.PaymentMethodId, wallet.GetValueOrDefault(r.Id)?.WalletAccountId, CustomerPaymentDirection.Refund,
            r.Amount, r.Id)).ToArray();
        var postings = await _refunds.Money.PrepareBatchAsync(shift.Value, moneyLines, cancellationToken);
        if (postings.IsFailure)
        {
            return Fail(postings.Error);
        }

        invoice.Status = SaleInvoiceStatus.Cancelled;
        if (balance is not null && saleEntry is not null)
        {
            _ledger.AppendCancellation(balance, cancellation, saleEntry);
        }

        await _context.SaveChangesAsync(cancellationToken);
        await _pricing.ReleaseAsync(invoice.Id, cashier, $"cancel-{cancellation.Id}", cancelled: true, cancellationToken);
        for (int index = 0; index < receipts.Count; index++)
        {
            var receipt = receipts[index];
            await _refunds.ReverseAsync(cancellation, receipt, balance, paymentEntries.GetValueOrDefault(receipt.Id),
                wallet.GetValueOrDefault(receipt.Id)?.WalletReference.Trim(), postings.Value[index], cancellationToken);
        }

        _activity.Add(new ActivityEntry(ActivityActions.SaleInvoiceCancelled, ActivityEntityTypes.SaleInvoice,
            invoice.Id.ToString(CultureInfo.InvariantCulture))
        {
            Reason = reason,
            Actor = new ActivityActor(cashier, invoice.BranchId),
            NewValues = new { invoice.Number, CancellationId = cancellation.Id, invoice.PaidAtPosting },
        });
        await _context.SaveChangesAsync(cancellationToken);

        return Result<SaleCancellationDetails>.Success(new(
            cancellation.Id, invoice.Id, invoice.Number, cancellation.CancelledAtUtc, invoice.PaidAtPosting));
    }

    private static Result<SaleCancellationDetails> Fail(Error error) => Result<SaleCancellationDetails>.Failure(error);
}
