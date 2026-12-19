using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Sales;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Sales;

internal sealed record ReturnedPiece(SaleLineUnit History, ProductUnit Unit);
internal sealed record PreparedReturnLine(SaleInvoiceLine Original, SaleReturnLine Entity, IReadOnlyList<ReturnedPiece> Units);
internal sealed record PreparedReturn(IReadOnlyList<PreparedReturnLine> Lines, decimal Goods, decimal Delivery, string? DeliveryReason)
{
    internal decimal Total => Goods + Delivery;
}

public sealed class SaleReturnPreparation
{
    private static readonly Error InvalidLines = Error.Validation("راجع بنود المرتجع والكميات والقطع المختارة.", "sale_return_lines_invalid");
    private static readonly Error Unavailable = Error.Conflict("الكمية أو القطعة اتردت بالفعل أو غير متاحة للرد.", "sale_return_quantity_unavailable");

    private readonly IAppDbContext _context;
    private readonly IBusinessCalendarProvider _calendars;

    public SaleReturnPreparation(IAppDbContext context, IBusinessCalendarProvider calendars)
    {
        _context = context;
        _calendars = calendars;
    }

    internal async Task<Result<PreparedReturn>> PrepareAsync(
        SaleInvoice invoice, SaleReturnRequest request, DateTime postedAt, bool exchange, CancellationToken cancellationToken, bool shipmentCorrection = false)
    {
        var requests = request.Lines.OfType<SaleReturnLineRequest>().ToArray();
        if (requests.Length == 0 || requests.Length > (shipmentCorrection ? 200 : 100) || requests.Length != request.Lines.Count
            || requests.Any(line => line.Quantity is <= 0 or > 1_000_000 || !Enum.IsDefined(line.Disposition)
                || string.IsNullOrWhiteSpace(line.Reason)))
        {
            return Fail(InvalidLines);
        }

        var calendar = await _calendars.GetAsync(cancellationToken);
        int elapsedDays = calendar.GetBusinessDate(postedAt).DayNumber
            - calendar.GetBusinessDate(invoice.PostedAtUtc).DayNumber;
        var lines = await PrepareLinesAsync(invoice, requests, shipmentCorrection ? null : elapsedDays, exchange, cancellationToken);
        if (lines.IsFailure)
        {
            return Fail(lines.Error);
        }

        string? deliveryReason = Clean(request.DeliveryRefundReason);
        bool deliveryAlreadyRefunded = request.RefundDeliveryFee && await _context.SaleReturns.AsNoTracking()
            .AnyAsync(ret => ret.OriginalInvoiceId == invoice.Id && ret.DeliveryFeeRefund > 0m, cancellationToken);
        decimal delivery;
        try
        {
            delivery = SaleReturnCalculator.DeliveryFeeRefund(
                invoice.DeliveryFee, request.RefundDeliveryFee, deliveryAlreadyRefunded, deliveryReason);
        }
        catch (InvalidOperationException)
        {
            return Fail(Error.Conflict("رسوم التوصيل تُرد مرة واحدة وبسبب مسجّل.", "sale_delivery_refund_unavailable"));
        }

        return Result<PreparedReturn>.Success(new(lines.Value, lines.Value.Sum(line => line.Entity.NetRefund),
            delivery, delivery > 0m ? deliveryReason : null));
    }

    internal async Task<Result<IReadOnlyList<PreparedReturnLine>>> PrepareCancellationAsync(
        SaleInvoice invoice, string reason, CancellationToken cancellationToken)
    {
        var requests = invoice.Lines.OrderBy(line => line.LineNo).Select(line => new SaleReturnLineRequest
        {
            OriginalSaleLineId = line.Id,
            Quantity = line.Quantity,
            Disposition = SaleReturnDisposition.Sellable,
            Reason = reason,
            SaleLineUnitIds = line.Units.Select(unit => unit.Id).ToArray(),
        }).ToArray();

        return await PrepareLinesAsync(invoice, requests, elapsedDays: null, exchange: false, cancellationToken);
    }

    private async Task<Result<IReadOnlyList<PreparedReturnLine>>> PrepareLinesAsync(
        SaleInvoice invoice, SaleReturnLineRequest[] requests, int? elapsedDays, bool exchange,
        CancellationToken cancellationToken)
    {
        var source = invoice.Lines.ToDictionary(line => line.Id);
        if (requests.Length == 0 || requests.Any(line => !source.ContainsKey(line.OriginalSaleLineId)))
        {
            return LineFail(InvalidLines);
        }

        var prior = await _context.SaleReturnLines.AsNoTracking()
            .Where(line => line.OriginalInvoiceId == invoice.Id)
            .GroupBy(line => line.OriginalSaleLineId)
            .Select(group => new { Line = group.Key, Quantity = group.Sum(line => line.Quantity) })
            .ToDictionaryAsync(line => line.Line, line => line.Quantity, cancellationToken);
        long[] selected = [.. requests.SelectMany(line => line.SaleLineUnitIds ?? [])];
        if (selected.Length > 1_000 || selected.Distinct().Count() != selected.Length)
        {
            return LineFail(InvalidLines);
        }

        var history = invoice.Lines.SelectMany(line => line.Units).ToDictionary(unit => unit.Id);
        if (selected.Any(id => !history.ContainsKey(id)))
        {
            return LineFail(InvalidLines);
        }

        var current = new Dictionary<long, ProductUnit>();
        if (selected.Length > 0)
        {
            if (await _context.SaleReturnUnits.AsNoTracking().AnyAsync(unit => selected.Contains(unit.SaleLineUnitId), cancellationToken))
            {
                return LineFail(Unavailable);
            }

            long[] unitIds = [.. selected.Select(id => history[id].ProductUnitId).Distinct()];
            current = await _context.ProductUnits.Where(unit => unit.BranchId == invoice.BranchId && unitIds.Contains(unit.Id))
                .ToDictionaryAsync(unit => unit.Id, cancellationToken);
        }

        var prepared = new List<PreparedReturnLine>(requests.Length);
        foreach (var request in requests)
        {
            var line = source[request.OriginalSaleLineId];
            int? validDays = exchange ? line.ExchangeDays : line.ReturnDays;
            if (elapsedDays is int days && (!line.ReturnAllowed || (validDays is int limit && days > limit)))
            {
                return LineFail(Error.Conflict("البند خارج سياسة الرد أو الاستبدال المسجلة عند البيع.", "sale_return_policy"));
            }

            int already = prior.GetValueOrDefault(line.Id);
            if (request.Quantity > line.Quantity - already)
            {
                return LineFail(Unavailable);
            }

            prior[line.Id] = already + request.Quantity;
            var requestedUnits = request.SaleLineUnitIds ?? [];
            if (line.Units.Count == 0 ? requestedUnits.Count > 0 : requestedUnits.Count != request.Quantity)
            {
                return LineFail(InvalidLines);
            }

            var pieces = new List<ReturnedPiece>();
            foreach (long id in requestedUnits)
            {
                var sold = history[id];
                if (sold.SaleLineId != line.Id
                    || !current.TryGetValue(sold.ProductUnitId, out var unit)
                    || unit.VariantId != line.VariantId || unit.SaleLineId != line.Id || unit.Status != ProductUnitStatus.Sold)
                {
                    return LineFail(Unavailable);
                }

                pieces.Add(new ReturnedPiece(sold, unit));
            }

            var amounts = pieces.Count == 0
                ? SaleReturnCalculator.CalculateQuantityReturn(line.Quantity, already, request.Quantity, line.NetAmount, line.CostAmount)
                : new SaleReturnAmounts(pieces.Sum(piece => piece.History.NetAmount), pieces.Sum(piece => piece.History.UnitCost));
            var entity = new SaleReturnLine
            {
                OriginalInvoiceId = invoice.Id,
                OriginalSaleLineId = line.Id,
                Quantity = request.Quantity,
                NetRefund = amounts.NetRefund,
                ReversedCost = amounts.ReversedCost,
                CostUnknown = line.CostUnknown,
                Disposition = request.Disposition,
                Reason = request.Reason.Trim(),
                ConditionNotes = Clean(request.ConditionNotes),
            };
            foreach (var piece in pieces)
            {
                entity.Units.Add(new SaleReturnUnit
                {
                    OriginalSaleLineId = line.Id,
                    SaleLineUnitId = piece.History.Id,
                });
            }

            prepared.Add(new PreparedReturnLine(line, entity, pieces));
        }

        return Result<IReadOnlyList<PreparedReturnLine>>.Success(prepared);
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static Result<PreparedReturn> Fail(Error error) => Result<PreparedReturn>.Failure(error);

    private static Result<IReadOnlyList<PreparedReturnLine>> LineFail(Error error) =>
        Result<IReadOnlyList<PreparedReturnLine>>.Failure(error);
}
