using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Finance;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebReportReader(IAppDbContext db, IBusinessCalendarProvider calendars)
{
    public async Task<Result<WebStoreReport>> SummaryAsync(int branch, WebReportQuery request, CancellationToken token)
    {
        var period = await PeriodAsync(request, token);
        if (period.IsFailure) return Result<WebStoreReport>.Failure(period.Error);
        var range = period.Value;
        var start = range.StartUtc;
        var to = range.EndUtc;
        await using var transaction = await db.BeginConsistentReadAsync(token);

        var trading = await WebTradingReport.ReadAsync(db, branch, range, token);
        var outstandingStock = WebTradingReport.Shipments(db, branch).Where(row => row.ExecutedAtUtc < to &&
            (row.Parcel.DeliveredAtUtc == null || row.Parcel.DeliveredAtUtc >= to) &&
            (row.Parcel.ReturnedAtUtc == null || row.Parcel.ReturnedAtUtc >= to) &&
            !db.ShippingEvents.Any(evidence => evidence.BranchId == branch && evidence.ShippingOrderId == row.Parcel.Id &&
                evidence.EventType == ShippingEventKind.Cancelled && evidence.OccurredAtUtc < to));

        var positions = await (from parcel in outstandingStock
                               join line in db.WebFulfillmentLines.AsNoTracking() on parcel.FulfillmentId equals line.FulfillmentId
                               where line.BranchId == branch
                               group new { parcel, line } by parcel.Parcel.DispatchedAtUtc < to into rows
                               select new
                               {
                                   Dispatched = rows.Key, Units = rows.Sum(row => (long)row.line.Quantity),
                                   KnownCost = rows.Sum(row => row.line.CostUnknown ? 0m : row.line.TotalCost),
                                   Unknown = rows.Sum(row => row.line.CostUnknown ? (long)row.line.Quantity : 0L),
                               }).ToListAsync(token);
        int stagedOrders = await outstandingStock.CountAsync(row => row.Parcel.DispatchedAtUtc == null || row.Parcel.DispatchedAtUtc >= to, token);
        int transitOrders = await outstandingStock.CountAsync(row => row.Parcel.DispatchedAtUtc < to, token);
        var staged = positions.SingleOrDefault(row => !row.Dispatched);
        var transit = positions.SingleOrDefault(row => row.Dispatched);

        var ledger = await (from entry in db.MoneyEntries.AsNoTracking()
                            join header in db.MoneyTransactions.AsNoTracking() on entry.TransactionId equals header.Id
                            where entry.BranchId == branch && header.BranchId == branch && header.OccurredAtUtc >= start &&
                                header.OccurredAtUtc < to && (header.Kind == MoneyTransactionKind.WebReceipt || header.Kind == MoneyTransactionKind.WebRefund)
                            group entry by header.Kind into rows
                            select new { Kind = rows.Key, Amount = rows.Sum(row => row.SignedAmount) })
            .ToDictionaryAsync(row => row.Kind, row => row.Amount, token);
        var dues = db.WebRefundDues.AsNoTracking().Where(row => row.BranchId == branch && row.CreatedAtUtc < to);
        decimal raised = await dues.Where(row => row.CreatedAtUtc >= start).SumAsync(row => row.DueAmount, token);
        decimal totalDues = await dues.SumAsync(row => row.DueAmount, token);
        decimal totalPayments = await db.WebRefundPayments.AsNoTracking().Where(row => row.BranchId == branch && row.PostedAtUtc < to)
            .SumAsync(row => row.Amount, token);
        var offsets = from balance in db.WebRefusalBalances.AsNoTracking()
                      join resolution in db.WebOrderEvents.AsNoTracking() on balance.ResolutionEventId equals resolution.Id
                      where balance.BranchId == branch && resolution.BranchId == branch && resolution.OccurredAtUtc < to
                      select new { resolution.OccurredAtUtc, balance.AppliedFromLateReceipt };
        decimal totalOffsets = await offsets.SumAsync(row => row.AppliedFromLateReceipt, token);
        decimal periodOffsets = await offsets.Where(row => row.OccurredAtUtc >= start).SumAsync(row => row.AppliedFromLateReceipt, token);

        await transaction.CommitAsync(token);
        return Result<WebStoreReport>.Success(new(branch, start, to, trading,
            new(stagedOrders, staged?.Units ?? 0, staged?.KnownCost ?? 0m, staged?.Unknown ?? 0),
            new(transitOrders, transit?.Units ?? 0, transit?.KnownCost ?? 0m, transit?.Unknown ?? 0),
            ledger.GetValueOrDefault(MoneyTransactionKind.WebReceipt),
            new(raised, -ledger.GetValueOrDefault(MoneyTransactionKind.WebRefund), periodOffsets,
                totalDues - totalPayments - totalOffsets)));
    }

    public async Task<Result<PagedResult<WebShipmentMovement>>> MovementAsync(int branch, WebReportPageQuery request, CancellationToken token)
    {
        var period = await PeriodAsync(request, token);
        if (period.IsFailure) return Result<PagedResult<WebShipmentMovement>>.Failure(period.Error);
        var start = period.Value.StartUtc;
        var to = period.Value.EndUtc;
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var shipments = from shipment in WebTradingReport.Shipments(db, branch)
                        join order in db.WebOrders.AsNoTracking() on shipment.OrderId equals order.Id
                        where order.BranchId == branch
                        let cancellation = db.ShippingEvents.AsNoTracking().Where(evidence => evidence.BranchId == branch &&
                            evidence.ShippingOrderId == shipment.Parcel.Id && evidence.EventType == ShippingEventKind.Cancelled)
                            .Select(evidence => (DateTime?)evidence.OccurredAtUtc).FirstOrDefault()
                        where (shipment.ExecutedAtUtc >= start && shipment.ExecutedAtUtc < to) ||
                            (shipment.Parcel.DispatchedAtUtc >= start && shipment.Parcel.DispatchedAtUtc < to) ||
                            (shipment.Parcel.DeliveredAtUtc >= start && shipment.Parcel.DeliveredAtUtc < to) ||
                            (shipment.Parcel.RefusedAtUtc >= start && shipment.Parcel.RefusedAtUtc < to) ||
                            (shipment.Parcel.ReturnedAtUtc >= start && shipment.Parcel.ReturnedAtUtc < to) ||
                            (cancellation >= start && cancellation < to)
                        orderby shipment.ExecutedAtUtc descending, shipment.FulfillmentId descending
                        select new WebShipmentMovement(order.Number, shipment.Parcel.Number, shipment.Parcel.Status,
                            shipment.ExecutedAtUtc, shipment.Parcel.DispatchedAtUtc, shipment.Parcel.DeliveredAtUtc,
                            shipment.Parcel.RefusedAtUtc, shipment.Parcel.ReturnedAtUtc, cancellation,
                            shipment.Parcel.GoodsNet, shipment.Parcel.DeliveryFee, shipment.Parcel.CodCollected);
        int count = await shipments.CountAsync(token);
        var rows = await shipments.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToArrayAsync(token);
        await transaction.CommitAsync(token);
        return Result<PagedResult<WebShipmentMovement>>.Success(new(rows, request.Page, request.PageSize, count));
    }

    public async Task<Result<PagedResult<WebReturnMovement>>> ReturnsAsync(int branch, WebReportPageQuery request, CancellationToken token)
    {
        var period = await PeriodAsync(request, token);
        if (period.IsFailure) return Result<PagedResult<WebReturnMovement>>.Failure(period.Error);
        var start = period.Value.StartUtc;
        var to = period.Value.EndUtc;
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var corrections = from correction in db.WebCorrections.AsNoTracking()
                          join order in db.WebOrders.AsNoTracking() on correction.OrderId equals order.Id
                          join parcel in db.ShippingOrders.AsNoTracking() on correction.ShippingOrderId equals parcel.Id
                          where correction.BranchId == branch && order.BranchId == branch && parcel.BranchId == branch &&
                              correction.PostedAtUtc >= start && correction.PostedAtUtc < to
                          orderby correction.PostedAtUtc descending, correction.Id descending
                          select new WebReturnMovement(correction.Id, order.Number, parcel.Number, correction.PostedAtUtc,
                              correction.GoodsRefund, correction.DeliveryFeeRefund, correction.Lines.Sum(line => (long)line.Quantity),
                              correction.Lines.Sum(line => line.CostUnknown ? 0m : line.RestoredCost),
                              correction.Lines.Sum(line => line.CostUnknown ? (long)line.Quantity : 0L));
        int count = await corrections.CountAsync(token);
        var rows = await corrections.Skip((request.Page - 1) * request.PageSize).Take(request.PageSize).ToArrayAsync(token);
        await transaction.CommitAsync(token);
        return Result<PagedResult<WebReturnMovement>>.Success(new(rows, request.Page, request.PageSize, count));
    }

    internal async Task<WebDashboardSummary> DashboardAsync(int branch, DateTime now, CancellationToken token)
    {
        var orders = db.WebOrders.AsNoTracking().Where(row => row.BranchId == branch && row.ExpiresAtUtc > now);
        var pending = orders.Where(row => row.Status == WebOrderStatus.PendingReview);
        var due = db.WebRefundDues.AsNoTracking().Where(row => row.BranchId == branch);
        var openDues = await due.CountAsync(row => row.DueAmount >
            (db.WebRefundPayments.Where(payment => payment.BranchId == branch && payment.DueId == row.Id).Sum(payment => (decimal?)payment.Amount) ?? 0m) +
            (db.WebRefusalBalances.Where(balance => balance.BranchId == branch && balance.LateReceiptDueId == row.Id)
                .Sum(balance => (decimal?)balance.AppliedFromLateReceipt) ?? 0m), token);
        return new(await pending.CountAsync(token), await pending.CountAsync(row => row.ExpiresAtUtc <= now.AddHours(2), token),
            await orders.CountAsync(row => row.Status == WebOrderStatus.AwaitingApproval, token),
            await db.WebPaymentProofs.CountAsync(row => row.BranchId == branch && row.Status == WebPaymentProofStatus.Pending, token),
            await WebTradingReport.Shipments(db, branch).CountAsync(row => row.Parcel.Status == ShippingStatus.ReturnInTransit ||
                row.Parcel.Status == ShippingStatus.Inspecting, token), openDues,
            await db.WebRefusalBalances.CountAsync(row => row.BranchId == branch && row.ResolutionEventId == null &&
                row.ChargeAmount > row.AppliedFromPrepayment, token));
    }

    private async Task<Result<UtcRange>> PeriodAsync(WebReportQuery request, CancellationToken token) =>
        FinanceReportPeriods.Resolve(await calendars.GetAsync(token), request.From, request.To, request.Period, request.PeriodDate);
}
