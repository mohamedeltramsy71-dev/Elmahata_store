using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Application.Promotions;
using Elmahata.Application.Sales;
using Elmahata.Application.Shipping;
using Elmahata.Application.Stock;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebFulfillmentRequest
{
    [MaxLength(101, ErrorMessage = ValidationMessages.MaxLength)]
    public IReadOnlyList<WebFulfillmentSelection> Serials { get; init; } = [];
}

public sealed class WebFulfillmentSelection
{
    public long PriceLineId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required), MaxLength(1000, ErrorMessage = ValidationMessages.MaxLength)]
    public IReadOnlyList<long> ProductUnitIds { get; init; } = [];
}

public sealed record WebFulfillmentLineDetails(long PriceLineId, int VariantId, int Quantity, bool SerialTracked);
public sealed record WebFulfillmentUnitOption(long Id, string Serial1, string? Serial2);
public sealed record WebFulfillmentResult(Guid OrderId, WebOrderStatus Status, SaleShipment? Shipment, WebCheckoutDetails? ProposedQuote = null);

public sealed class WebOrderFulfillment(IAppDbContext db, IClock clock, ICurrentUser staff, WebBranchScope scope,
    SaleStockReader shelf, IStockService stock, WebOrderBenefits benefits, ShippingQuoteService rates,
    WebOrderPayments payments, WebOrderLifecycle lifecycle, IDocumentNumberService numbers)
{
    private static readonly Error Missing = Error.NotFound("الطلب غير متاح.", "web_order_not_found");
    private static readonly Error Closed = Error.Conflict("الطلب غير متاح للتنفيذ.", "web_order_state_conflict");
    private static readonly Error PendingProof = Error.Conflict("راجع إثباتات الدفع المعلّقة قبل تأكيد الطلب.", "web_order_payment_proof_pending");
    private static readonly Error InvalidUnits = Error.Conflict("راجع القطع المختارة لكل بند.", "web_fulfillment_units_invalid");

    public async Task<Result<IReadOnlyList<WebFulfillmentLineDetails>>> LinesAsync(int branch, long id, CancellationToken token)
    {
        RequireBranch(branch);
        var document = await db.WebOrderAttempts.AsNoTracking()
            .Where(row => row.BranchId == branch && row.OrderId == id && row.IsCurrent)
            .Select(row => (long?)row.PriceDocumentId).SingleOrDefaultAsync(token);
        if (document is null) return Result<IReadOnlyList<WebFulfillmentLineDetails>>.Failure(Missing);
        var lines = await LoadLinesAsync(branch, document.Value, token);
        return Result<IReadOnlyList<WebFulfillmentLineDetails>>.Success(lines
            .Select(row => new WebFulfillmentLineDetails(row.Price.Id, row.Price.VariantId, row.Price.Quantity, row.SerialTracked)).ToArray());
    }

    public async Task<Result<IReadOnlyList<WebFulfillmentUnitOption>>> UnitOptionsAsync(int branch, long id, long priceLineId,
        long? afterId, CancellationToken token)
    {
        RequireBranch(branch);
        var variant = await (from attempt in db.WebOrderAttempts.AsNoTracking()
                             join price in db.PriceLines.IgnoreQueryFilters().AsNoTracking() on attempt.PriceDocumentId equals price.PriceDocumentId
                             join order in db.WebOrders.AsNoTracking() on attempt.OrderId equals order.Id
                             join item in db.ProductVariants.AsNoTracking() on price.VariantId equals item.Id
                             where attempt.BranchId == branch && order.BranchId == branch && attempt.OrderId == id &&
                                 attempt.IsCurrent && order.Status == WebOrderStatus.PendingReview && price.Id == priceLineId &&
                                 item.Product.IsSerialTracked
                             select (int?)price.VariantId).SingleOrDefaultAsync(token);
        if (variant is null) return Result<IReadOnlyList<WebFulfillmentUnitOption>>.Failure(Missing);
        var units = await db.ProductUnits.AsNoTracking().Where(row => row.BranchId == branch && row.VariantId == variant &&
                row.Location == StockLocation.Goods && row.Status == ProductUnitStatus.InStock && row.Id > (afterId ?? 0))
            .OrderBy(row => row.Id).Take(100)
            .Select(row => new WebFulfillmentUnitOption(row.Id, row.Serial1, row.Serial2)).ToListAsync(token);
        return Result<IReadOnlyList<WebFulfillmentUnitOption>>.Success(units);
    }

    public async Task<Result<WebFulfillmentResult>> ConfirmAsync(int branch, long id, WebFulfillmentRequest request, CancellationToken token)
    {
        var actor = RequireBranch(branch);
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Fulfillment requires the caller's transaction.");
        var order = await db.WebOrders.SingleOrDefaultAsync(row => row.BranchId == branch && row.Id == id, token);
        if (order is null) return Result<WebFulfillmentResult>.Failure(Missing);
        if (order.Status != WebOrderStatus.PendingReview || order.ExpiresAtUtc <= clock.UtcNow)
            return Result<WebFulfillmentResult>.Failure(Closed);

        db.Entry(order).Property(row => row.Status).IsModified = true;
        await db.SaveChangesAsync(token);

        // Approval takes the same order write lock. Proof submission holds its order read
        // through its serializable transaction, so it cannot commit across this check.
        if (await db.WebPaymentProofs.AnyAsync(row => row.BranchId == branch && row.OrderId == id &&
                row.Status == WebPaymentProofStatus.Pending, token))
            return Result<WebFulfillmentResult>.Failure(PendingProof);

        var attempt = await db.WebOrderAttempts.AsNoTracking()
            .SingleAsync(row => row.BranchId == branch && row.OrderId == id && row.IsCurrent, token);
        var document = await db.PriceDocuments.IgnoreQueryFilters().AsNoTracking().SingleAsync(row =>
            row.BranchId == branch && row.Id == attempt.PriceDocumentId && row.Channel == PromotionChannel.Web &&
            row.WebOrderKey == attempt.WebOrderKey && row.AccountId == order.AccountId, token);
        var snapshot = JsonSerializer.Deserialize<WebCheckoutDetails>(attempt.Snapshot)!;
        if (document.QuoteFingerprint != attempt.QuoteFingerprint || document.Total != snapshot.Total)
            return Result<WebFulfillmentResult>.Failure(Closed);

        var lines = await LoadLinesAsync(branch, document.Id, token);
        if (lines.Count == 0 || lines.Count != snapshot.Lines.Count) return Result<WebFulfillmentResult>.Failure(Closed);

        var chosen = new Dictionary<long, IReadOnlyList<long>>();
        if (request.Serials is null || request.Serials.Any(row => row is null || row.ProductUnitIds is null ||
                !chosen.TryAdd(row.PriceLineId, row.ProductUnitIds)) ||
            chosen.Keys.Any(key => !lines.Any(row => row.Price.Id == key && row.SerialTracked)) ||
            lines.Any(row => row.SerialTracked && (!chosen.TryGetValue(row.Price.Id, out var units) || units.Count != row.Price.Quantity)))
            return Result<WebFulfillmentResult>.Failure(InvalidUnits);

        var locked = await shelf.LockAsync(branch, lines.Select(row => new PostSaleLineRequest
        {
            VariantId = row.Price.VariantId, Quantity = row.Price.Quantity, ProductUnitIds = chosen.GetValueOrDefault(row.Price.Id),
        }).ToArray(), token);
        if (locked.IsFailure) return Result<WebFulfillmentResult>.Failure(locked.Error);

        var rate = await rates.FindAsync(branch, new ShippingRateSelection
        {
            CompanyId = attempt.CompanyId, GovernorateId = attempt.GovernorateId,
        }, lockForPosting: true, token);
        if (rate.IsFailure) return Result<WebFulfillmentResult>.Failure(rate.Error);
        if (rate.Value.RateId != attempt.RateId || rate.Value.Amount != snapshot.Shipping.Fee)
        {
            var proposed = await lifecycle.RequoteAsync(branch, id, new WebOrderRequoteRequest(), token);
            return proposed.IsSuccess
                ? Result<WebFulfillmentResult>.Success(new(order.PublicId, WebOrderStatus.AwaitingApproval, null, proposed.Value))
                : Result<WebFulfillmentResult>.Failure(proposed.Error);
        }

        var paid = await payments.ReadAsync(branch, id, token);
        if (paid.Applied < 0m || paid.Applied > document.Total) return Result<WebFulfillmentResult>.Failure(Closed);
        var amounts = new ShippingAmounts(document.GoodsNet, document.DeliveryFee, paid.Applied);
        var confirmed = await benefits.ConfirmBenefitsAsync(new(new(branch, order.AccountId), attempt.WebOrderKey), token);
        if (confirmed.IsFailure) return Result<WebFulfillmentResult>.Failure(confirmed.Error);

        var release = await stock.ReleaseAsync(new StockReserveRequest(branch, lines
            .Select(row => new StockLine(row.Price.VariantId, row.Price.Quantity)).ToArray()), token);
        if (release.IsFailure) return Result<WebFulfillmentResult>.Failure(release.Error);

        var moves = new List<StockLine>();
        foreach (var row in lines)
        {
            if (!row.SerialTracked)
            {
                moves.Add(new StockLine(row.Price.VariantId, row.Price.Quantity) { SourceLineId = row.Price.Id });
                continue;
            }

            moves.AddRange(chosen[row.Price.Id].Select(unitId =>
            {
                var unit = locked.Value.Units[unitId];
                return new StockLine(row.Price.VariantId, 1, unit.UnitCost) { SourceLineId = row.Price.Id, Unit = unit };
            }));
        }

        var moved = await stock.MoveAsync(new StockMoveRequest(branch, StockMovementType.SaleOut, StockLocation.Goods, moves)
        {
            SourceType = DocumentType.WebOrder, SourceId = id,
        }, token);
        if (moved.IsFailure) return Result<WebFulfillmentResult>.Failure(moved.Error);

        var now = clock.UtcNow;
        var number = await numbers.NextAsync(branch, DocumentType.ShippingOrder, token);
        var shipment = Shipment(order, attempt, snapshot, amounts, number.Text, actor, now);
        db.ShippingOrders.Add(shipment);
        await db.SaveChangesAsync(token);
        db.ShippingEvents.Add(new ShippingEvent
        {
            BranchId = branch, ShippingOrderId = shipment.Id, ActorId = actor, OccurredAtUtc = now,
            EventType = ShippingEventKind.Created, FromStatus = ShippingStatus.None, ToStatus = shipment.Status, EventKey = "web-fulfilled",
        });

        var fulfilled = new WebFulfillment { BranchId = branch, OrderId = id, AttemptId = attempt.Id,
            ShippingOrderId = shipment.Id, ExecutedById = actor, ExecutedAtUtc = now };
        db.WebFulfillments.Add(fulfilled);
        await db.SaveChangesAsync(token);
        var offset = 0;
        foreach (var row in lines)
        {
            var price = row.Price;
            var selected = chosen.GetValueOrDefault(price.Id) ?? [];
            var movements = moved.Value.Skip(offset).Take(row.SerialTracked ? selected.Count : 1).ToArray();
            offset += movements.Length;
            var issued = new WebFulfillmentLine
            {
                BranchId = branch, FulfillmentId = fulfilled.Id, PriceLineId = price.Id, VariantId = price.VariantId,
                Quantity = price.Quantity, NetAmount = price.NetAmount, SerialTracked = row.SerialTracked,
                CostUnknown = movements.Any(move => move.CostUnknown),
                TotalCost = movements.Sum(move => move.UnitCost * -move.QuantityChange),
            };
            db.WebFulfillmentLines.Add(issued);
            if (selected.Count == 0) continue;

            var shares = SaleReturnCalculator.AllocateSerialNet(price.NetAmount, price.Quantity, selected);
            foreach (var share in shares)
            {
                var unit = locked.Value.Units[share.ProductUnitId];
                unit.Status = ProductUnitStatus.Sold;
                unit.SaleLineId = null;
                unit.SoldAtUtc = now;
                unit.WarrantyEndsAtUtc = row.WarrantyDays is int days ? now.AddDays(days) : null;
                issued.Units.Add(new WebFulfillmentUnit
                {
                    BranchId = branch, FulfillmentId = fulfilled.Id, ProductUnitId = unit.Id,
                    Serial1Snapshot = unit.Serial1, Serial2Snapshot = unit.Serial2, ActualCost = unit.UnitCost, NetShare = share.NetAmount,
                });
            }
        }

        order.Status = WebOrderStatus.Fulfilled;
        order.Events.Add(new WebOrderEvent
        {
            BranchId = branch, AttemptId = attempt.Id, EventKey = "fulfilled", Kind = "Fulfilled",
            FromStatus = WebOrderStatus.PendingReview, ToStatus = order.Status,
            OccurredAtUtc = now, ActorKind = WebOrderActorKind.Staff, StaffId = actor,
        });
        await db.SaveChangesAsync(token);
        return Result<WebFulfillmentResult>.Success(new(order.PublicId, order.Status, SaleShipment.FromOrder(shipment)));
    }

    private async Task<IReadOnlyList<Line>> LoadLinesAsync(int branch, long document, CancellationToken token)
    {
        var records = await (from price in db.PriceLines.IgnoreQueryFilters().AsNoTracking()
                             join source in db.WebOrderLineSnapshots.AsNoTracking() on price.Id equals source.PriceLineId
                             join variant in db.ProductVariants.AsNoTracking() on price.VariantId equals variant.Id
                             where source.BranchId == branch && price.PriceDocumentId == document
                             orderby price.LineNo
                             select new { Price = price, variant.Product.IsSerialTracked, source.PolicySnapshot }).ToListAsync(token);
        return records.Select(row => new Line(row.Price, row.IsSerialTracked, ReadWarranty(row.PolicySnapshot))).ToArray();
    }

    private static int? ReadWarranty(string policy)
    {
        using var snapshot = JsonDocument.Parse(policy);
        return snapshot.RootElement.TryGetProperty("WarrantyDays", out var days) &&
            days.ValueKind == JsonValueKind.Number ? days.GetInt32() : null;
    }

    private int RequireBranch(int branch) => scope.BranchId == branch && staff.UserId is int id
        ? id : throw new InvalidOperationException("Fulfillment requires a staff branch.");

    private static ShippingOrder Shipment(WebOrder order, WebOrderAttempt attempt, WebCheckoutDetails snapshot,
        ShippingAmounts amounts, string number, int actor, DateTime now) => new()
    {
        BranchId = order.BranchId, Number = number, SourceKind = ShippingSourceKind.Web, Status = ShippingStatus.Ready,
        WebOrderKey = attempt.WebOrderKey, PriceDocumentId = attempt.PriceDocumentId, CustomerId = order.CustomerId,
        CompanyId = attempt.CompanyId, RateId = attempt.RateId, GovernorateId = attempt.GovernorateId,
        CreatedAtUtc = now, CreatedById = actor, LastEventAtUtc = now,
        CompanyNameSnapshot = snapshot.Shipping.CompanyName, GovernorateSnapshot = snapshot.Shipping.GovernorateName,
        RecipientName = snapshot.Address.RecipientName, RecipientPhone = snapshot.Address.Phone,
        City = snapshot.Address.City, Address = snapshot.Address.Address, PostalCode = snapshot.Address.PostalCode,
        Total = amounts.Total, GoodsNet = amounts.GoodsNet, DeliveryFee = amounts.DeliveryFee,
        PaidAtDispatch = amounts.PaidAtDispatch, CreditOffset = amounts.CreditOffset, CodExpected = amounts.CodExpected,
    };

    private sealed record Line(PriceLine Price, bool SerialTracked, int? WarrantyDays);
}
