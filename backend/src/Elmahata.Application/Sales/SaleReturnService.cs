using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Customers;
using Elmahata.Application.Numbering;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

internal sealed record ExchangePosting(SaleReturn Return, decimal BalanceBeforeReturn, SaleReceiptDraft? Refund, IReadOnlySet<long> LockedCampaignIds, ShippingQuote? Shipping);

public sealed partial class SaleReturnService
{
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
    private readonly SalePostingService _sales;
    private readonly IDocumentNumberService _numbers;
    private readonly CashierPromotionPricing _pricing;
    private readonly ShippingQuoteService _shipping;

    public SaleReturnService(
        IAppDbContext context, ICurrentUser user, IClock clock, IActivityLogger activity,
        SaleShiftResolver shifts, SaleCorrectionLocks locks, SaleReturnPreparation prepare, SaleReturnStockWriter stock,
        CustomerLedgerWriter ledger, SaleRefundWriter refunds, SalePostingService sales, IDocumentNumberService numbers, CashierPromotionPricing pricing, ShippingQuoteService shipping)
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
        _sales = sales;
        _numbers = numbers;
        _pricing = pricing;
        _shipping = shipping;
    }

    private int Cashier => _user.UserId ?? throw new InvalidOperationException("A cashier must be signed in.");

    public Task<Result<SaleReturnDetails>> CreateAsync(SaleReturnRequest request, CancellationToken cancellationToken) =>
        CreateCoreAsync(request, null, false, cancellationToken);

    public Task<Result<SaleReturnDetails>> ReturnDeliveredAsync(long shipmentId, SaleReturnRequest request, CancellationToken token) =>
        CreateCoreAsync(request, shipmentId, false, token);

    public Task<Result<SaleReturnDetails>> CorrectUnsentAsync(long shipmentId, ShippingReturnPostingRequest request, CancellationToken token) =>
        CreateCoreAsync(new SaleReturnRequest { MachineKey = request.MachineKey, Reason = request.Reason, Refund = request.Refund },
            shipmentId, true, token);

    private async Task<Result<SaleReturnDetails>> CreateCoreAsync(SaleReturnRequest request, long? shipmentId,
        bool closedShiftCorrection, CancellationToken cancellationToken)
    {
        var stage = await PrepareAsync(request, replacement: null, cancellationToken, shipmentId, closedShiftCorrection);
        if (stage.IsFailure)
        {
            return Result<SaleReturnDetails>.Failure(stage.Error);
        }

        var work = stage.Value;
        decimal? after = work.Invoice.CustomerId.HasValue
            ? work.OpeningBalance + (work.ClosedShiftCancellation?.CodExpected ?? 0m) - work.Return.TotalCredit
            : null;
        if (work.ClosedShiftCancellation is { } unsent && (work.Refund?.Request.Amount ?? 0m) > unsent.PaidAtDispatch)
        {
            return Result<SaleReturnDetails>.Failure(Error.Conflict(
                "المبلغ المطلوب رده يتجاوز المقبوض على الفاتورة.", "sale_refund_invalid"));
        }
        var refundError = SaleRefundWriter.CheckRefund(work.Return.TotalCredit, 0m, after, work.Refund?.Request.Amount ?? 0m);
        if (refundError is not null)
        {
            return Result<SaleReturnDetails>.Failure(refundError);
        }

        if (work.ClosedShiftCancellation is { } order)
        {
            await ShippingSaleCorrection.CancelAsync(_context, _ledger, _activity, order, work.Balance,
                work.Return.PostedAtUtc, Cashier, work.Return.Reason, cancellationToken);
        }
        var stock = await RestoreAsync(work, cancellationToken);
        if (stock.IsFailure)
        {
            return Result<SaleReturnDetails>.Failure(stock.Error);
        }

        var ret = work.Return;
        var postings = await _refunds.Money.PrepareBatchAsync(work.Shift, work.Refund is { } draft
            ? [SalePostingPayments.MoneyLine(draft, CustomerPaymentDirection.Refund)] : [], cancellationToken);
        if (postings.IsFailure)
        {
            return Result<SaleReturnDetails>.Failure(postings.Error);
        }

        ret.Number = (await _numbers.NextAsync(ret.BranchId, DocumentType.SaleReturn, cancellationToken)).Text;
        var refund = await _refunds.WriteAsync(ret, work.Refund, work.Balance, exchangeId: null,
            postings.Value.SingleOrDefault(), cancellationToken);
        LogReturn(ret);
        await _context.SaveChangesAsync(cancellationToken);
        return Result<SaleReturnDetails>.Success(ToDetails(ret, refund));
    }

    public async Task<Result<ExchangeResult>> ExchangeAsync(PostExchangeRequest request, CancellationToken cancellationToken)
    {
        var stage = await PrepareAsync(request, request.Replacement, cancellationToken);
        if (stage.IsFailure)
        {
            return Result<ExchangeResult>.Failure(stage.Error);
        }

        var work = stage.Value;
        var stock = await RestoreAsync(work, cancellationToken);
        if (stock.IsFailure)
        {
            return Result<ExchangeResult>.Failure(stock.Error);
        }

        var posted = await _sales.PostReplacementAsync(
            request.Replacement, new ExchangePosting(work.Return, work.OpeningBalance, work.Refund, work.LockedCampaignIds, work.Shipping), cancellationToken);
        if (posted.IsFailure)
        {
            return Result<ExchangeResult>.Failure(posted.Error);
        }

        // The controller returns a conflict for a changed quote. The idempotency transaction rolls back the staged return.
        if (posted.Value.PriceChange is { } changed)
        {
            return Result<ExchangeResult>.Success(new(null, changed));
        }

        LogReturn(work.Return);
        await _context.SaveChangesAsync(cancellationToken);
        return Result<ExchangeResult>.Success(new(posted.Value.Exchange, null));
    }

    public async Task<Result<SaleReturnDetails>> GetAsync(long id, CancellationToken cancellationToken)
    {
        var ret = await _context.SaleReturns.AsNoTracking().Include(item => item.Lines).ThenInclude(line => line.Units)
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (ret is null)
        {
            return Result<SaleReturnDetails>.Failure(Error.NotFound("المرتجع غير موجود."));
        }

        var refund = await _context.CustomerPayments.AsNoTracking()
            .SingleOrDefaultAsync(item => item.ReturnId == id && item.Direction == CustomerPaymentDirection.Refund, cancellationToken);
        return Result<SaleReturnDetails>.Success(ToDetails(ret, refund));
    }

    public async Task<Result<ExchangeDetails>> GetExchangeAsync(long id, CancellationToken cancellationToken)
    {
        var exchange = await _context.Exchanges.AsNoTracking()
            .Include(item => item.ReplacementInvoice).SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (exchange is null)
        {
            return Result<ExchangeDetails>.Failure(Error.NotFound("الاستبدال غير موجود."));
        }

        decimal refunded = await _context.CustomerPayments.AsNoTracking()
            .Where(item => item.ExchangeId == id && item.Direction == CustomerPaymentDirection.Refund)
            .SumAsync(item => item.Amount, cancellationToken);
        return Result<ExchangeDetails>.Success(ToExchange(exchange, exchange.ReplacementInvoice, refunded));
    }

    internal static ExchangeDetails ToExchange(Exchange exchange, SaleInvoice invoice, decimal refunded) => new(
        exchange.Id, exchange.Number, exchange.BranchId, exchange.ShiftId, exchange.ReturnId, exchange.ReplacementInvoiceId,
        exchange.OffsetAmount, invoice.Total, invoice.PaidAtPosting, refunded, invoice.DueAtPosting);

    private async Task<Result<ReturnWork>> PrepareAsync(
        SaleReturnRequest request, PostSaleRequest? replacement, CancellationToken cancellationToken,
        long? shipmentId = null, bool closedShiftCorrection = false)
    {
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return Result<ReturnWork>.Failure(Error.Validation("اكتب سبب المرتجع."));
        }

        var replacements = replacement?.Lines.OfType<PostSaleLineRequest>().ToArray() ?? [];
        if (replacement is not null && (replacements.Length is 0 or > 100 || replacements.Length != replacement.Lines.Count
            || replacements.Any(line => line.VariantId <= 0 || line.ProductUnitIds is { Count: > 1_000 })
            || replacements.Sum(line => line.ProductUnitIds?.Count ?? 0) > 1_000))
        {
            return Result<ReturnWork>.Failure(Error.Validation("راجع بنود الفاتورة البديلة."));
        }

        var found = await _shifts.AcquireAsync(Cashier, request.MachineKey, cancellationToken);
        if (found.IsFailure)
        {
            return Result<ReturnWork>.Failure(found.Error);
        }

        Shift shift = found.Value;
        long invoiceId = request.InvoiceId;
        if (shipmentId is long id)
        {
            var source = await _context.ShippingOrders.AsNoTracking().Where(row => row.BranchId == shift.BranchId && row.Id == id)
                .Select(row => row.SaleInvoiceId).SingleOrDefaultAsync(cancellationToken);
            if (source is not long linked || (!closedShiftCorrection && invoiceId != linked))
            {
                return Result<ReturnWork>.Failure(Error.NotFound("فاتورة شحنة الكاشير غير موجودة.", "shipping_order_not_found"));
            }

            invoiceId = linked;
        }

        var locked = shipmentId is long expectedShipment
            ? await _locks.AcquireShipmentAsync(invoiceId, shift.BranchId, expectedShipment, cancellationToken)
            : await _locks.AcquireAsync(invoiceId, shift.BranchId, replacements, cancellationToken);
        if (locked.IsFailure)
        {
            return Result<ReturnWork>.Failure(locked.Error);
        }

        var invoice = locked.Value;
        if (replacement is not null && (replacement.CustomerId != invoice.CustomerId
            || !string.Equals(replacement.MachineKey.Trim(), request.MachineKey.Trim(), StringComparison.OrdinalIgnoreCase)))
        {
            return Result<ReturnWork>.Failure(Error.Validation("الاستبدال يتطلب نفس العميل وجهاز الكاشير."));
        }

        ShippingOrder? closedCancellation = null;
        if (shipmentId is long selectedShipment)
        {
            var order = await _context.ShippingOrders.SingleAsync(row => row.BranchId == shift.BranchId &&
                row.Id == selectedShipment, cancellationToken);
            if (order.CustomerId != invoice.CustomerId ||
                order.Status != (closedShiftCorrection ? ShippingStatus.Ready : ShippingStatus.Delivered))
            {
                return Result<ReturnWork>.Failure(Error.Conflict(
                    "حالة الشحنة لا تسمح بإجراء هذا التصحيح.", "shipping_sale_correction_unavailable"));
            }

            if (closedShiftCorrection)
            {
                if (!await _context.Shifts.AnyAsync(row => row.BranchId == shift.BranchId && row.Id == invoice.ShiftId &&
                    row.Status == ShiftStatus.Closed, cancellationToken))
                {
                    return Result<ReturnWork>.Failure(Error.Conflict(
                        "استخدم إلغاء الشحنة من وردية البيع المفتوحة.", "shipping_original_shift_not_closed"));
                }

                if (!await ShippingSaleCorrection.HasMatchingAssignmentAsync(_context, order, cancellationToken))
                {
                    return Result<ReturnWork>.Failure(Error.Conflict("قيد تفويض الشحنة غير مطابق.", "shipping_sale_correction_unavailable"));
                }

                closedCancellation = order;
                request = new SaleReturnRequest
                {
                    InvoiceId = invoice.Id, MachineKey = request.MachineKey, Refund = request.Refund, Reason = request.Reason,
                    RefundDeliveryFee = invoice.DeliveryFee > 0m, DeliveryRefundReason = request.Reason,
                    Lines = invoice.Lines.OrderBy(line => line.LineNo).Select(line => new SaleReturnLineRequest
                    {
                        OriginalSaleLineId = line.Id, Quantity = line.Quantity, Disposition = SaleReturnDisposition.Sellable,
                        Reason = request.Reason, SaleLineUnitIds = line.Units.Select(unit => unit.Id).ToArray(),
                    }).ToArray(),
                };
            }
        }

        DateTime posted = _clock.UtcNow;
        if (closedCancellation is not null && posted < closedCancellation.LastEventAtUtc)
        {
            posted = closedCancellation.LastEventAtUtc;
        }
        var result = await _prepare.PrepareAsync(invoice, request, posted, replacement is not null, cancellationToken, shipmentCorrection: closedShiftCorrection);
        if (result.IsFailure)
        {
            return Result<ReturnWork>.Failure(result.Error);
        }

        var receipts = await _refunds.PrepareAsync(request.Refund, cancellationToken);
        if (receipts.IsFailure)
        {
            return Result<ReturnWork>.Failure(receipts.Error);
        }

        var prepared = result.Value;
        var returnedUnitIds = prepared.Lines.SelectMany(line => line.Units).Select(piece => piece.Unit.Id).ToHashSet();
        if (replacements.SelectMany(line => line.ProductUnitIds ?? []).Any(returnedUnitIds.Contains))
        {
            return Result<ReturnWork>.Failure(Error.Conflict("اختر جهازًا بديلًا مختلفًا عن الجهاز المرتجع."));
        }

        var shipping = await _shipping.ForSaleAsync(shift.BranchId, replacement?.Delivery is not null,
            replacement?.Delivery?.Shipping, lockForPosting: true, cancellationToken);
        if (shipping.IsFailure)
        {
            return Result<ReturnWork>.Failure(shipping.Error);
        }

        var campaignIds = await _pricing.LockAsync(shift.BranchId, replacements.Select(line => line.VariantId), invoice.Id, cancellationToken);
        var balance = await _ledger.LockBalanceAsync(invoice.CustomerId, invoice.BranchId, cancellationToken);
        decimal opening = balance?.Balance ?? 0m;
        if (closedCancellation is not null && (prepared.Total != invoice.Total || (invoice.Total > 0m && balance is null)))
        {
            return Result<ReturnWork>.Failure(Error.Conflict("أرصدة الفاتورة أو بنودها غير متطابقة.", "shipping_sale_correction_unavailable"));
        }

        if (closedCancellation is not null && balance is not null && posted < balance.UpdatedAtUtc)
        {
            posted = balance.UpdatedAtUtc;
        }
        try
        {
            if (invoice.CustomerId.HasValue)
            {
                decimal released = CustomerLedgerRules.NextBalance(opening, closedCancellation?.CodExpected ?? 0m);
                _ = CustomerLedgerRules.NextBalance(released, -prepared.Total);
            }
        }
        catch (ArgumentOutOfRangeException)
        {
            return Result<ReturnWork>.Failure(Error.Conflict("رصيد العميل بعد العملية يتجاوز الحد المسموح."));
        }

        var ret = CreateReturn(invoice, shift, prepared, posted, request.Reason.Trim());
        return Result<ReturnWork>.Success(new(invoice, ret, prepared, balance, opening, receipts.Value.SingleOrDefault(), shift, campaignIds, shipping.Value.Quote, closedCancellation));
    }

    private SaleReturn CreateReturn(SaleInvoice invoice, Shift shift, PreparedReturn prepared, DateTime posted, string reason)
    {
        var ret = new SaleReturn
        {
            Number = $"TMP-{Guid.NewGuid():N}"[..20],
            BranchId = invoice.BranchId,
            ShiftId = shift.Id,
            PostedById = Cashier,
            PostedAtUtc = posted,
            OriginalInvoiceId = invoice.Id,
            CustomerId = invoice.CustomerId,
            GoodsRefund = prepared.Goods,
            TotalCredit = prepared.Total,
            DeliveryFeeRefund = prepared.Delivery,
            DeliveryRefundReason = prepared.DeliveryReason,
            Reason = reason,
        };
        foreach (var line in prepared.Lines)
        {
            ret.Lines.Add(line.Entity);
        }

        return ret;
    }

    private async Task<Result> RestoreAsync(ReturnWork work, CancellationToken cancellationToken)
    {
        var ret = work.Return;
        _context.SaleReturns.Add(ret);
        await _context.SaveChangesAsync(cancellationToken);

        var result = await _stock.RestoreAsync(ret.BranchId, ret.ShiftId,
            DocumentType.SaleReturn, ret.Id, work.Prepared.Lines, ret.Reason, cancellationToken);
        if (result.IsFailure)
        {
            return result;
        }

        await _pricing.ReleaseAsync(ret.OriginalInvoiceId, ret.PostedById, $"return-{ret.Id}", cancelled: false, cancellationToken);

        if (ret.CustomerId is int id && ret.TotalCredit > 0m)
        {
            work.Balance ??= _ledger.CreateBalance(id, ret.BranchId);
            _ledger.AppendReturn(work.Balance, ret);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result.Success();
    }

    private void LogReturn(SaleReturn ret) => _activity.Add(new ActivityEntry(
        ActivityActions.SaleReturnPosted, ActivityEntityTypes.SaleReturn, ret.Id.ToString(CultureInfo.InvariantCulture))
    {
        Actor = new ActivityActor(ret.PostedById, ret.BranchId),
        Reason = ret.Reason,
        NewValues = new { ret.Number, ret.OriginalInvoiceId, ret.TotalCredit, ret.DeliveryFeeRefund },
    });

    private static SaleReturnDetails ToDetails(SaleReturn ret, CustomerPayment? refund) => new(
        ret.Id, ret.Number, ret.OriginalInvoiceId, ret.BranchId, ret.ShiftId, ret.CustomerId, ret.PostedAtUtc,
        ret.GoodsRefund, ret.DeliveryFeeRefund, ret.TotalCredit, ret.Reason, refund?.Number, refund?.Amount ?? 0m,
        ret.Lines.OrderBy(line => line.Id).Select(line => new SaleReturnLineDetails(
            line.Id, line.OriginalSaleLineId, line.Quantity, line.Disposition, line.NetRefund, line.Reason,
            line.ConditionNotes, line.Units.Select(unit => unit.SaleLineUnitId).Order().ToArray())).ToArray());

    private sealed record ReturnWork(
        SaleInvoice Invoice, SaleReturn Return, PreparedReturn Prepared,
        CustomerBranchBalance? OriginalBalance, decimal OpeningBalance, SaleReceiptDraft? Refund, Shift Shift, IReadOnlySet<long> LockedCampaignIds, ShippingQuote? Shipping, ShippingOrder? ClosedShiftCancellation = null)
    {
        internal CustomerBranchBalance? Balance { get; set; } = OriginalBalance;
    }
}
