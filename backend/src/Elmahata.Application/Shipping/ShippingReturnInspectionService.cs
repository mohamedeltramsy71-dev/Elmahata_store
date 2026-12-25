using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Shipping;

public sealed class ShippingReturnInspectionService(IAppDbContext db, StockBranchResolver branches, ShippingOrderLocks locks,
    ICurrentUser user, IClock clock, IActivityLogger activity)
{
    private static readonly Error Unavailable = Error.Conflict("المرتجع غير متاح لهذه العملية.", "shipping_return_unavailable");
    private static readonly Error Mismatch = Error.Conflict(
        "راجع أرقام البنود والكميات والسيريالات مقارنةً بالشحنة الأصلية.", "shipping_return_inspection_mismatch");

    public async Task<Result<ShippingReturnInspection>> GetAsync(long id, int? branchId, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<ShippingReturnInspection>.Failure(branch.Error);
        }

        await using var tx = await db.BeginConsistentReadAsync(token);
        var order = await db.ShippingOrders.AsNoTracking().SingleOrDefaultAsync(
            row => row.Id == id && row.BranchId == branch.Value, token);
        var shipmentReturn = await FindReturnAsync(branch.Value, id, token);
        if (order is null || shipmentReturn is null)
        {
            return Result<ShippingReturnInspection>.Failure(Error.NotFound("ملف المرتجع غير موجود.", "shipping_return_not_found"));
        }

        var result = await ReadAsync(order, shipmentReturn, token);
        await tx.CommitAsync(token);
        return result;
    }

    public async Task<Result<ShippingReturnInspection>> ReceiveAsync(long id, int? branchId, CancellationToken token)
    {
        var locked = await LockAsync(id, branchId, token);
        if (locked.IsFailure)
        {
            return Result<ShippingReturnInspection>.Failure(locked.Error);
        }

        var (order, shipmentReturn, actorId) = locked.Value;
        if (order.Status == ShippingStatus.Inspecting && shipmentReturn.ReceivedAtUtc.HasValue)
        {
            return await ReadAsync(order, shipmentReturn, token);
        }

        if (order.Status != ShippingStatus.ReturnInTransit)
        {
            return Result<ShippingReturnInspection>.Failure(Unavailable);
        }

        var from = order.Status;
        order.Status = ShippingLifecycle.Transition(from, ShippingAction.ReceiveReturn);
        var at = EventTime(order);
        shipmentReturn.ReceivedAtUtc = at;
        shipmentReturn.ReceivedById = actorId;
        order.LastEventAtUtc = at;
        var received = new ShippingEvent
        {
            BranchId = order.BranchId, ShippingOrderId = order.Id, ActorId = actorId, OccurredAtUtc = at,
            EventType = ShippingEventKind.ReturnReceived, FromStatus = from, ToStatus = order.Status, EventKey = "return-received",
        };
        db.ShippingEvents.Add(received);
        Record(ActivityActions.ShippingReturnReceived, order, actorId, new { ReturnId = shipmentReturn.Id });
        await db.SaveChangesAsync(token);
        await locks.RecordWebEventAsync(order, received, token);
        return await ReadAsync(order, shipmentReturn, token);
    }

    public async Task<Result<ShippingReturnInspection>> InspectAsync(long id, int? branchId, InspectShippingReturnRequest request,
        CancellationToken token)
    {
        var locked = await LockAsync(id, branchId, token);
        if (locked.IsFailure)
        {
            return Result<ShippingReturnInspection>.Failure(locked.Error);
        }

        var (order, shipmentReturn, actorId) = locked.Value;
        if (order.Status != ShippingStatus.Inspecting || shipmentReturn.ReceivedAtUtc is null)
        {
            return Result<ShippingReturnInspection>.Failure(Unavailable);
        }

        var expected = await ExpectedLinesAsync(order, token);
        var matched = MatchLines(shipmentReturn, request.Lines, expected);
        if (matched is null)
        {
            return Result<ShippingReturnInspection>.Failure(Mismatch);
        }

        var previous = await db.ShipmentReturnLines.Where(row => row.BranchId == order.BranchId &&
            row.ReturnId == shipmentReturn.Id).ToListAsync(token);
        if (previous.Count > 0)
        {
            db.ShipmentReturnLines.RemoveRange(previous);
            await db.SaveChangesAsync(token);
        }

        var totals = matched.GroupBy(row => row.SourceLineNo).ToDictionary(group => group.Key, group => group.Sum(row => row.Quantity));
        shipmentReturn.InspectedAtUtc = expected.Count > 0 && expected.All(row => totals.GetValueOrDefault(row.Key) == row.Value.Quantity)
            ? EventTime(order)
            : null;

        db.ShipmentReturnLines.AddRange(matched);
        Record(ActivityActions.ShippingReturnInspected, order, actorId,
            new { ReturnId = shipmentReturn.Id, Complete = shipmentReturn.InspectedAtUtc.HasValue, LineCount = matched.Count });
        await db.SaveChangesAsync(token);
        return await ReadAsync(order, shipmentReturn, token);
    }

    public async Task<Result<ShippingReturnInspection>> AssignLossAsync(long id, int? branchId,
        AssignShippingRefusalLossRequest request, CancellationToken token)
    {
        if (!Enum.IsDefined(request.LossBearer))
        {
            return Result<ShippingReturnInspection>.Failure(Error.Validation("حدد من يتحمل تكلفة الرفض."));
        }

        var locked = await LockAsync(id, branchId, token);
        if (locked.IsFailure)
        {
            return Result<ShippingReturnInspection>.Failure(locked.Error);
        }

        var (order, shipmentReturn, actorId) = locked.Value;
        if (order.Status != ShippingStatus.Inspecting || shipmentReturn.ReceivedAtUtc is null)
        {
            return Result<ShippingReturnInspection>.Failure(Unavailable);
        }

        if (shipmentReturn.LossBearer != request.LossBearer)
        {
            var previous = shipmentReturn.LossBearer;
            shipmentReturn.LossBearer = request.LossBearer;
            shipmentReturn.DecidedById = actorId;
            Record(ActivityActions.ShippingRefusalLossAssigned, order, actorId,
                new { ReturnId = shipmentReturn.Id, Previous = previous, shipmentReturn.LossBearer });
            await db.SaveChangesAsync(token);
        }

        return await ReadAsync(order, shipmentReturn, token);
    }

    private async Task<Result<(ShippingOrder Order, ShipmentReturn Return, int ActorId)>> LockAsync(long id, int? branchId,
        CancellationToken token)
    {
        if (id <= 0 || user.UserId is not int actorId)
        {
            return Result<(ShippingOrder, ShipmentReturn, int)>.Failure(Unavailable);
        }

        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<(ShippingOrder, ShipmentReturn, int)>.Failure(branch.Error);
        }

        var locked = await locks.AcquireAsync(branch.Value, id, token);
        if (locked.IsFailure)
        {
            return Result<(ShippingOrder, ShipmentReturn, int)>.Failure(locked.Error);
        }

        var shipmentReturn = await FindReturnAsync(branch.Value, id, token);
        return shipmentReturn is null
            ? Result<(ShippingOrder, ShipmentReturn, int)>.Failure(Unavailable)
            : Result<(ShippingOrder, ShipmentReturn, int)>.Success((locked.Value, shipmentReturn, actorId));
    }

    private Task<ShipmentReturn?> FindReturnAsync(int branchId, long id, CancellationToken token) =>
        db.ShipmentReturns.SingleOrDefaultAsync(row => row.BranchId == branchId && row.ShippingOrderId == id, token);

    private async Task<Dictionary<int, ExpectedLine>> ExpectedLinesAsync(ShippingOrder order, CancellationToken token)
    {
        if (order.SaleInvoiceId is long invoiceId)
        {
            var originals = await db.SaleInvoiceLines.AsNoTracking().Where(row => row.InvoiceId == invoiceId &&
                row.Invoice.BranchId == order.BranchId).Include(row => row.Units).ToListAsync(token);
            return originals.ToDictionary(row => row.LineNo, row => new ExpectedLine(row.Id, null, row.Quantity,
                row.Units.Count > 0, row.Units.Select(unit =>
                    new ExpectedUnit(unit.ProductUnitId, unit.Serial1Snapshot, unit.Serial2Snapshot)).ToArray()));
        }

        var fulfillment = await db.WebFulfillments.AsNoTracking().Include(row => row.Lines).ThenInclude(row => row.Units)
            .SingleOrDefaultAsync(row => row.BranchId == order.BranchId && row.ShippingOrderId == order.Id, token);
        var executed = fulfillment?.Lines.ToDictionary(row => row.PriceLineId);
        var web = await (
            from line in db.PriceLines.AsNoTracking()
            join variant in db.ProductVariants.IgnoreQueryFilters().AsNoTracking() on line.VariantId equals variant.Id
            where line.PriceDocumentId == order.PriceDocumentId && line.Document.BranchId == order.BranchId
            select new { line.Id, line.LineNo, line.Quantity, variant.Product.IsSerialTracked }).ToListAsync(token);
        return web.ToDictionary(row => row.LineNo, row =>
        {
            var original = executed?.GetValueOrDefault(row.Id);
            return new ExpectedLine(null, row.Id, original?.Quantity ?? row.Quantity, original?.SerialTracked ?? row.IsSerialTracked,
                original?.Units.Select(unit => new ExpectedUnit(unit.ProductUnitId, unit.Serial1Snapshot, unit.Serial2Snapshot)).ToArray() ?? []);
        });
    }

    private static List<ShipmentReturnLine>? MatchLines(ShipmentReturn shipmentReturn, ShippingReturnInspectionLineRequest[]? lines,
        IReadOnlyDictionary<int, ExpectedLine> expected)
    {
        if (lines is null || lines.Any(row => row is null || row.Quantity <= 0 ||
            !Enum.IsDefined(row.Disposition) || row.Units is null || row.Notes?.Trim().Length > 500))
        {
            return null;
        }

        var seenUnits = new HashSet<long>();
        var matched = new List<ShipmentReturnLine>();
        foreach (var group in lines.GroupBy(row => row.SourceLineNo))
        {
            if (!expected.TryGetValue(group.Key, out var source) || group.Sum(row => (long)row.Quantity) > source.Quantity ||
                group.Select(row => row.Disposition).Distinct().Count() != group.Count())
            {
                return null;
            }

            foreach (var line in group)
            {
                if (line.Units.Length != (source.RequiresSerials ? line.Quantity : 0))
                {
                    return null;
                }

                var ids = new List<long>();
                foreach (var unit in line.Units)
                {
                    var original = unit is null ? null : source.Units.FirstOrDefault(row =>
                        string.Equals(row.Serial1Snapshot, unit.Serial1?.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(row.Serial2Snapshot, Clean(unit.Serial2), StringComparison.OrdinalIgnoreCase));
                    if (original is null || !seenUnits.Add(original.ProductUnitId))
                    {
                        return null;
                    }

                    ids.Add(original.ProductUnitId);
                }

                matched.Add(new ShipmentReturnLine
                {
                    BranchId = shipmentReturn.BranchId, ReturnId = shipmentReturn.Id, SourceLineNo = line.SourceLineNo,
                    SaleInvoiceLineId = source.SaleLineId, PriceLineId = source.PriceLineId, Quantity = line.Quantity,
                    Disposition = line.Disposition, Notes = Clean(line.Notes), ProductUnitIds = ids.Order().ToArray(),
                });
            }
        }

        return matched;
    }

    private async Task<Result<ShippingReturnInspection>> ReadAsync(ShippingOrder order, ShipmentReturn shipmentReturn, CancellationToken token)
    {
        var lines = await db.ShipmentReturnLines.AsNoTracking().Where(row => row.BranchId == order.BranchId &&
                row.ReturnId == shipmentReturn.Id).OrderBy(row => row.SourceLineNo).ThenBy(row => row.Disposition)
            .Select(row => new ShippingReturnInspectionLine(row.SourceLineNo, row.Quantity, row.Disposition, row.ProductUnitIds, row.Notes))
            .ToArrayAsync(token);
        decimal? chargeForReview = null;
        if (shipmentReturn.WebCorrectionKey is not null)
        {
            var balance = await db.WebRefusalBalances.AsNoTracking().SingleOrDefaultAsync(row =>
                row.BranchId == order.BranchId && row.ShipmentReturnId == shipmentReturn.Id, token);
            chargeForReview = balance is not null
                ? balance.ResolutionEventId.HasValue ? 0m : balance.ChargeAmount - balance.AppliedFromPrepayment
                : shipmentReturn.LossBearer == RefusalLossBearer.Customer
                    ? Math.Max(0m, shipmentReturn.OutboundActual!.Value + shipmentReturn.ReturnActual!.Value - order.PaidAtDispatch)
                    : 0m;
        }
        return Result<ShippingReturnInspection>.Success(new(SaleShipment.FromOrder(order), shipmentReturn.Id,
            shipmentReturn.ReceivedAtUtc, shipmentReturn.ReceivedById, shipmentReturn.InspectedAtUtc, shipmentReturn.LossBearer,
            shipmentReturn.DecidedById, shipmentReturn.CostsConfirmedAtUtc, lines, chargeForReview));
    }

    private void Record(string action, ShippingOrder order, int actorId, object values) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.ShippingOrder, order.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actorId, order.BranchId), NewValues = values,
        });

    private DateTime EventTime(ShippingOrder order)
    {
        var at = clock.UtcNow;
        return at < order.LastEventAtUtc ? order.LastEventAtUtc : at;
    }

    private static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record ExpectedLine(long? SaleLineId, long? PriceLineId, int Quantity, bool RequiresSerials, ExpectedUnit[] Units);
    private sealed record ExpectedUnit(long ProductUnitId, string Serial1Snapshot, string? Serial2Snapshot);
}
