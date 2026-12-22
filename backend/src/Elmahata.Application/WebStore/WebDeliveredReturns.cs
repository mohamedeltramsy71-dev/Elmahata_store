using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Imports;
using Elmahata.Application.Promotions;
using Elmahata.Application.Shipping;
using Elmahata.Domain.Common;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class PostWebReturnRequest
{
    public Guid CorrectionKey { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;

    public decimal DeliveryFeeRefund { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? DeliveryRefundReason { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(200, ErrorMessage = ValidationMessages.MaxLength)]
    public WebReturnItemRequest[] Lines { get; init; } = [];
}

public sealed class WebReturnItemRequest
{
    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long PriceLineId { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    [EnumDataType(typeof(SaleReturnDisposition), ErrorMessage = ValidationMessages.EnumValue)]
    public SaleReturnDisposition Disposition { get; init; }

    [MaxLength(1000, ErrorMessage = ValidationMessages.MaxLength)]
    public InspectedShippingUnit[] Units { get; init; } = [];

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }
}

public sealed record WebReturnedLine(long FulfillmentLineId, int Quantity, SaleReturnDisposition Disposition, decimal NetRefund);
public sealed record WebReturnDetails(long Id, Guid CorrectionKey, long ShippingOrderId, DateTime PostedAtUtc, string Reason,
    decimal GoodsRefund, decimal DeliveryFeeRefund, IReadOnlyList<WebReturnedLine> Lines)
{
    public decimal RefundDue => GoodsRefund + DeliveryFeeRefund;
}

public sealed class WebDeliveredReturns(IAppDbContext db, WebBranchScope scope, ShippingOrderLocks shipments,
    WebReturnStock stock, WebOrderBenefits benefits, WebOrderPayments payments, ICurrentUser user, IClock clock,
    IBusinessCalendarProvider calendars, IFileHasher hasher)
{
    private static readonly Error Missing = Error.NotFound("طلب الموقع غير موجود.", "web_order_not_found");
    private static readonly Error Unavailable = Error.Conflict("الطلب غير متاح للمرتجع.", "web_return_unavailable");
    private static readonly Error QuantityUnavailable = Error.Conflict("الكمية أو السيريال غير متاح للمرتجع.", "web_return_quantity_unavailable");
    private static readonly Error Policy = Error.Conflict("البند خارج سياسة المرتجع المسجلة.", "web_return_policy");
    private static readonly Error FeeUnavailable = Error.Conflict("مبلغ رد الشحن أكبر من الرسم المتبقي.", "web_return_delivery_fee_unavailable");
    private static readonly Error Invalid = Error.Validation("بيانات المرتجع غير صالحة.", "web_return_invalid");

    public async Task<Result<IReadOnlyList<WebReturnDetails>>> ListAsync(int branch, long id, long? afterId, CancellationToken token)
    {
        RequireStaff(branch);
        if (!await db.WebOrders.AnyAsync(row => row.BranchId == branch && row.Id == id, token))
            return Result<IReadOnlyList<WebReturnDetails>>.Failure(Missing);

        var returns = await db.WebCorrections.AsNoTracking().Include(row => row.Lines)
            .Where(row => row.BranchId == branch && row.OrderId == id && row.Id > (afterId ?? 0))
            .OrderBy(row => row.Id).Take(100).ToArrayAsync(token);
        return Result<IReadOnlyList<WebReturnDetails>>.Success(returns.Select(Details).ToArray());
    }

    public async Task<Result<WebReturnDetails>> PostAsync(int branch, long id, PostWebReturnRequest request, CancellationToken token)
    {
        int actor = RequireStaff(branch);
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("A web return requires a transaction.");
        if (request.CorrectionKey == Guid.Empty || string.IsNullOrWhiteSpace(request.Reason) || request.Reason.Trim().Length > 300 ||
            request.DeliveryFeeRefund < 0m || request.DeliveryFeeRefund != Money.Round2(request.DeliveryFeeRefund) ||
            request.DeliveryRefundReason?.Trim().Length > 300 ||
            (request.DeliveryFeeRefund > 0m && string.IsNullOrWhiteSpace(request.DeliveryRefundReason)) ||
            request.Lines is not { Length: > 0 and <= 200 } || request.Lines.Any(row => row is null ||
                row.PriceLineId <= 0 || row.Quantity is <= 0 or > 1_000_000 || !Enum.IsDefined(row.Disposition) ||
                row.Units is null || row.Notes?.Trim().Length > 500) ||
            request.Lines.Sum(row => (long)row.Units.Length) > 1000 ||
            request.Lines.Select(row => (row.PriceLineId, row.Disposition)).Distinct().Count() != request.Lines.Length)
            return Result<WebReturnDetails>.Failure(Invalid);

        var source = await db.WebFulfillments.AsNoTracking().Include(row => row.Lines).ThenInclude(row => row.Units)
            .SingleOrDefaultAsync(row => row.BranchId == branch && row.OrderId == id, token);
        if (source is null) return Result<WebReturnDetails>.Failure(Unavailable);

        await stock.LockAsync(source, token);
        var locked = await shipments.AcquireAsync(branch, source.ShippingOrderId, token);
        if (locked.IsFailure) return Result<WebReturnDetails>.Failure(locked.Error);
        var parcel = locked.Value;
        var order = await db.WebOrders.AsNoTracking().SingleAsync(row => row.BranchId == branch && row.Id == id, token);
        if (order.Status != WebOrderStatus.Fulfilled || parcel.SourceKind != ShippingSourceKind.Web ||
            parcel.Status != ShippingStatus.Delivered || parcel.DeliveredAtUtc is not DateTime delivered ||
            parcel.WebOrderKey is not Guid benefitKey || parcel.PriceDocumentId is not long priceDocument)
            return Result<WebReturnDetails>.Failure(Unavailable);

        var digest = hasher.Hash(JsonSerializer.SerializeToUtf8Bytes(request));
        var scopeReturns = db.WebCorrections.AsNoTracking().Where(row => row.BranchId == branch && row.OrderId == id);
        var previous = await scopeReturns.Include(row => row.Lines)
            .SingleOrDefaultAsync(row => row.CorrectionKey == request.CorrectionKey, token);
        if (previous is not null)
            return previous.RequestDigest == digest
                ? Result<WebReturnDetails>.Success(Details(previous))
                : Result<WebReturnDetails>.Failure(Error.Conflict("مفتاح المرتجع مستخدم ببيانات مختلفة.", "web_return_key_reused"));

        var priorDelivery = await scopeReturns.SumAsync(row => row.DeliveryFeeRefund, token);
        if (request.DeliveryFeeRefund > parcel.DeliveryFee - priorDelivery)
            return Result<WebReturnDetails>.Failure(FeeUnavailable);

        var previousLines = scopeReturns.SelectMany(row => row.Lines);
        var cumulative = await previousLines.GroupBy(row => row.FulfillmentLineId)
            .Select(group => new { Line = group.Key, Quantity = group.Sum(row => row.Quantity) })
            .ToDictionaryAsync(row => row.Line, row => row.Quantity, token);
        var returnedUnits = (await previousLines.SelectMany(row => row.Units).Select(row => row.FulfillmentUnitId)
            .ToArrayAsync(token)).ToHashSet();

        var issued = source.Lines.ToDictionary(row => row.PriceLineId);
        var policy = await (from line in db.PriceLines.IgnoreQueryFilters().AsNoTracking()
                            join snapshot in db.WebOrderLineSnapshots.AsNoTracking() on line.Id equals snapshot.PriceLineId
                            where line.PriceDocumentId == priceDocument && snapshot.BranchId == branch &&
                                snapshot.AttemptId == source.AttemptId
                            select new { line.Id, line.LineNo, snapshot.PolicySnapshot })
            .ToDictionaryAsync(row => row.Id, token);
        if (source.Lines.Any(row => !policy.ContainsKey(row.PriceLineId)))
            return Result<WebReturnDetails>.Failure(Unavailable);

        var now = clock.UtcNow;
        var at = now < delivered ? delivered : now;
        var calendar = await calendars.GetAsync(token);
        int days = calendar.GetBusinessDate(at).DayNumber - calendar.GetBusinessDate(delivered).DayNumber;
        var correction = new WebCorrection
        {
            BranchId = branch, OrderId = id, FulfillmentId = source.Id, ShippingOrderId = parcel.Id,
            CorrectionKey = request.CorrectionKey, RequestDigest = digest, ActorId = actor, PostedAtUtc = at,
            Reason = request.Reason.Trim(), DeliveryFeeRefund = request.DeliveryFeeRefund,
            DeliveryRefundReason = request.DeliveryFeeRefund == 0m ? null : request.DeliveryRefundReason!.Trim(),
        };
        var moves = new List<WebStockReturnLine>();
        foreach (var item in request.Lines.OrderBy(row => row.PriceLineId).ThenBy(row => row.Disposition))
        {
            if (!issued.TryGetValue(item.PriceLineId, out var line) || !policy.TryGetValue(item.PriceLineId, out var rules))
                return Result<WebReturnDetails>.Failure(QuantityUnavailable);
            if (!AllowsReturn(rules.PolicySnapshot, days)) return Result<WebReturnDetails>.Failure(Policy);

            int prior = cumulative.GetValueOrDefault(line.Id);
            if (item.Quantity > line.Quantity - prior || item.Units.Length != (line.SerialTracked ? item.Quantity : 0))
                return Result<WebReturnDetails>.Failure(QuantityUnavailable);

            var pieces = new List<WebFulfillmentUnit>();
            foreach (var serial in item.Units)
            {
                var piece = serial is null ? null : line.Units.SingleOrDefault(row =>
                    string.Equals(row.Serial1Snapshot, Clean(serial.Serial1), StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(row.Serial2Snapshot, Clean(serial.Serial2), StringComparison.OrdinalIgnoreCase));
                if (piece is null || !returnedUnits.Add(piece.Id))
                    return Result<WebReturnDetails>.Failure(QuantityUnavailable);
                pieces.Add(piece);
            }

            decimal net = line.SerialTracked ? pieces.Sum(row => row.NetShare) : SaleReturnCalculator.CalculateQuantityReturn(
                line.Quantity, prior, item.Quantity, line.NetAmount, originalCost: 0m).NetRefund;
            var returned = new WebReturnLine
            {
                FulfillmentLineId = line.Id, Quantity = item.Quantity, Disposition = item.Disposition,
                NetRefund = net, Notes = Clean(item.Notes), CostUnknown = line.CostUnknown,
                RestoredCost = line.CostUnknown ? 0m : line.SerialTracked ? pieces.Sum(row => row.ActualCost) :
                    Money.Round4(line.TotalCost / line.Quantity) * item.Quantity,
            };
            foreach (var piece in pieces) returned.Units.Add(new WebReturnUnit { FulfillmentUnitId = piece.Id });
            correction.Lines.Add(returned);
            moves.Add(new WebStockReturnLine(line, item.Quantity, item.Disposition, pieces.Select(row => row.ProductUnitId).ToArray(), returned.Notes));
            cumulative[line.Id] = prior + item.Quantity;
        }

        correction.GoodsRefund = correction.Lines.Sum(row => row.NetRefund);
        var restored = await stock.RestoreAsync(source, moves, correction.Reason, token);
        if (restored.IsFailure) return Result<WebReturnDetails>.Failure(restored.Error);

        string eventKey = $"web-return:{request.CorrectionKey:N}";
        var returnedByLineNo = source.Lines.ToDictionary(row => policy[row.PriceLineId].LineNo, row => cumulative.GetValueOrDefault(row.Id));
        var corrected = await benefits.RecordOrderCorrectionAsync(new(new(branch, order.AccountId), benefitKey),
            new(eventKey, Cancelled: false, HasReplacement: false, returnedByLineNo), token);
        if (corrected.IsFailure) return Result<WebReturnDetails>.Failure(corrected.Error);

        var entry = new WebOrderEvent
        {
            BranchId = branch, OrderId = id, AttemptId = source.AttemptId, EventKey = eventKey, Kind = "DeliveredReturn",
            FromStatus = order.Status, ToStatus = order.Status, OccurredAtUtc = at, ActorKind = WebOrderActorKind.Staff,
            StaffId = actor, Reason = correction.Reason,
        };
        db.WebCorrections.Add(correction);
        db.WebOrderEvents.Add(entry);
        await db.SaveChangesAsync(token);
        payments.AddDue(order, entry, correction.GoodsRefund + correction.DeliveryFeeRefund, WebRefundDueReason.DeliveredReturn,
            correction.Id);
        await db.SaveChangesAsync(token);
        return Result<WebReturnDetails>.Success(Details(correction));
    }

    private int RequireStaff(int branch) => scope.BranchId == branch && user.UserId is int actor
        ? actor : throw new InvalidOperationException("A web return requires a staff branch.");

    private static bool AllowsReturn(string policy, int elapsedDays)
    {
        using var document = JsonDocument.Parse(policy);
        var settings = document.RootElement;
        return settings.TryGetProperty("ReturnAllowed", out var allowed) && allowed.ValueKind == JsonValueKind.True &&
            (!settings.TryGetProperty("ReturnDays", out var limit) || limit.ValueKind == JsonValueKind.Null ||
                (limit.TryGetInt32(out var days) && elapsedDays <= days));
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static WebReturnDetails Details(WebCorrection row) => new(row.Id, row.CorrectionKey, row.ShippingOrderId,
        row.PostedAtUtc, row.Reason, row.GoodsRefund, row.DeliveryFeeRefund, row.Lines
            .OrderBy(line => line.FulfillmentLineId).ThenBy(line => line.Disposition)
            .Select(line => new WebReturnedLine(line.FulfillmentLineId, line.Quantity, line.Disposition, line.NetRefund)).ToArray());
}
