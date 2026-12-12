using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Common;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// Registers pieces by their serial numbers. A number is unique across the company while its
/// piece is still in the shop. A piece that was sold, returned to the supplier or written off
/// comes back on its old record when its number is registered again.
/// </summary>
public sealed class ProductUnitService : IProductUnitService
{
    private const int MaxUnits = 500;
    private const int MaxSerialLength = 40;
    private const int MaxNotesLength = 500;
    private const decimal MaxCost = 1_000_000_000m;

    private readonly IAppDbContext _context;
    private readonly ISerialLock _serialLock;
    private readonly IStockService _stock;

    public ProductUnitService(IAppDbContext context, ISerialLock serialLock, IStockService stock)
    {
        _context = context;
        _serialLock = serialLock;
        _stock = stock;
    }

    public async Task<Result<IReadOnlyList<RegisteredUnit>>> RegisterAsync(
        RegisterUnitsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Registering units must run inside a transaction.");
        }

        if (request.Type is not (StockMovementType.OpeningBalance or StockMovementType.PurchaseIn))
        {
            return Fail(StockErrors.InvalidType);
        }

        if (request.Location is not (StockLocation.Goods or StockLocation.Storage))
        {
            return Fail(StockErrors.InvalidLocation);
        }

        var checkedUnits = Check(request.Units);

        if (checkedUnits.IsFailure)
        {
            return Fail(checkedUnits.Error);
        }

        var prepared = checkedUnits.Value;
        var ids = prepared.Select(unit => unit.Entry.VariantId).Distinct().ToList();
        var variants = await _context.ProductVariants
            .Where(variant => ids.Contains(variant.Id))
            .Select(variant => new { variant.Id, variant.Product.IsSerialTracked })
            .ToListAsync(cancellationToken);

        if (variants.Count != ids.Count)
        {
            return Fail(StockErrors.VariantNotFound);
        }

        if (variants.Any(variant => !variant.IsSerialTracked))
        {
            return Fail(ProductUnitErrors.NotSerialTracked);
        }

        if (!await _context.Branches.AnyAsync(branch => branch.Id == request.BranchId, cancellationToken))
        {
            return Fail(StockErrors.BranchNotFound);
        }

        var serials = prepared
            .SelectMany(unit => unit.Serial2 is null ? new[] { unit.Serial1 } : new[] { unit.Serial1, unit.Serial2 })
            .ToList();

        await _serialLock.LockAsync(serials, cancellationToken);

        // The branch filter must not hide a piece that another branch holds.
        var existing = await _context.ProductUnits
            .IgnoreQueryFilters()
            .Where(unit => serials.Contains(unit.Serial1)
                || (unit.Serial2 != null && serials.Contains(unit.Serial2)))
            .ToListAsync(cancellationToken);

        var revived = new List<(ProductUnit Unit, UnitEntry Entry, string? Serial2)>();
        var units = new List<ProductUnit>();

        foreach (var item in prepared)
        {
            var matches = existing.Where(unit => Matches(unit, item)).ToList();

            if (matches.Count == 0)
            {
                units.Add(NewUnit(request, item));

                continue;
            }

            var old = matches[0];

            if (matches.Count > 1
                || !SameText(old.Serial1, item.Serial1)
                || old.VariantId != item.Entry.VariantId
                || !HasLeftTheShop(old.Status))
            {
                return Fail(ProductUnitErrors.DuplicateSerial(ClashingSerial(matches, item)));
            }

            revived.Add((old, item.Entry, item.Serial2));
            units.Add(old);
        }

        var lines = units
            .Select((unit, index) => new StockLine(
                unit.VariantId,
                1,
                prepared[index].Entry.UnitCost) { Unit = unit })
            .ToList();
        var moved = await _stock.MoveAsync(
            new StockMoveRequest(request.BranchId, request.Type, request.Location, lines)
            {
                SourceType = request.SourceType,
                SourceId = request.SourceId,
                ShiftId = request.ShiftId,
                ImportBatchId = request.ImportBatchId,
                Reason = request.Reason,
            },
            cancellationToken);

        if (moved.IsFailure)
        {
            return Fail(moved.Error);
        }

        // A returning piece is changed only now, so a refused request leaves its record alone.
        if (revived.Count > 0)
        {
            foreach (var (unit, entry, serial2) in revived)
            {
                Revive(unit, request, entry, serial2);
            }

            await _context.SaveChangesAsync(cancellationToken);
        }

        var reused = revived.Select(item => item.Unit).ToHashSet();
        var results = units
            .Select((unit, index) => new RegisteredUnit(
                unit.Id,
                unit.VariantId,
                unit.Serial1,
                unit.Serial2,
                unit.Location,
                reused.Contains(unit),
                moved.Value[index].MovementId))
            .ToList();

        return Result<IReadOnlyList<RegisteredUnit>>.Success(results);
    }

    private static Result<IReadOnlyList<Prepared>> CheckFail(Error error) =>
        Result<IReadOnlyList<Prepared>>.Failure(error);

    private static Result<IReadOnlyList<RegisteredUnit>> Fail(Error error) =>
        Result<IReadOnlyList<RegisteredUnit>>.Failure(error);

    private static bool SameText(string? left, string? right) =>
        left is not null && right is not null && string.Equals(left, right, StringComparison.OrdinalIgnoreCase);

    private static bool HasLeftTheShop(ProductUnitStatus status) =>
        status is ProductUnitStatus.Sold or ProductUnitStatus.ReturnedToSupplier or ProductUnitStatus.WrittenOff;

    private static bool Matches(ProductUnit unit, Prepared item) =>
        SameText(unit.Serial1, item.Serial1)
        || SameText(unit.Serial2, item.Serial1)
        || (item.Serial2 is not null && (SameText(unit.Serial1, item.Serial2) || SameText(unit.Serial2, item.Serial2)));

    private static string ClashingSerial(List<ProductUnit> matches, Prepared item)
    {
        var first = matches[0];

        if (SameText(first.Serial1, item.Serial1) || SameText(first.Serial2, item.Serial1))
        {
            return item.Serial1;
        }

        return item.Serial2 ?? item.Serial1;
    }

    private static ProductUnit NewUnit(RegisterUnitsRequest request, Prepared item) => new()
    {
        VariantId = item.Entry.VariantId,
        BranchId = request.BranchId,
        Location = request.Location,
        Serial1 = item.Serial1,
        Serial2 = item.Serial2,
        Condition = item.Entry.Condition,
        Status = ProductUnitStatus.InStock,
        UnitCost = Money.Round4(item.Entry.UnitCost),
        ConditionNotes = CleanNotes(item.Entry.ConditionNotes),
        PurchaseLineId = item.Entry.PurchaseLineId,
        WarrantyEndsAtUtc = item.Entry.WarrantyEndsAtUtc,
    };

    private static void Revive(ProductUnit unit, RegisterUnitsRequest request, UnitEntry entry, string? serial2)
    {
        unit.BranchId = request.BranchId;
        unit.Location = request.Location;
        unit.Serial2 = serial2 ?? unit.Serial2;
        unit.Condition = entry.Condition;
        unit.Status = ProductUnitStatus.InStock;
        unit.UnitCost = Money.Round4(entry.UnitCost);
        unit.ConditionNotes = CleanNotes(entry.ConditionNotes);
        unit.PurchaseLineId = entry.PurchaseLineId;
        unit.SaleLineId = null;
        unit.SoldAtUtc = null;
        unit.WarrantyEndsAtUtc = entry.WarrantyEndsAtUtc;
    }

    private static string? CleanNotes(string? notes) =>
        string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();

    private static Result<IReadOnlyList<Prepared>> Check(IReadOnlyList<UnitEntry>? entries)
    {
        if (entries is null || entries.Count == 0)
        {
            return CheckFail(ProductUnitErrors.NoUnits);
        }

        if (entries.Count > MaxUnits)
        {
            return CheckFail(ProductUnitErrors.TooManyUnits);
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var prepared = new List<Prepared>(entries.Count);

        foreach (var entry in entries)
        {
            var serial1 = SerialNumber.Normalize(entry.Serial1 ?? string.Empty);

            if (!IsAcceptable(serial1))
            {
                return CheckFail(ProductUnitErrors.InvalidSerial(serial1));
            }

            string? serial2 = null;

            if (!string.IsNullOrWhiteSpace(entry.Serial2))
            {
                serial2 = SerialNumber.Normalize(entry.Serial2);

                if (!IsAcceptable(serial2))
                {
                    return CheckFail(ProductUnitErrors.InvalidSerial(serial2));
                }

                if (SameText(serial1, serial2))
                {
                    return CheckFail(ProductUnitErrors.SameSerials(serial1));
                }
            }

            if (!Enum.IsDefined(entry.Condition))
            {
                return CheckFail(ProductUnitErrors.InvalidCondition);
            }

            if (entry.UnitCost is < 0 or > MaxCost)
            {
                return CheckFail(StockErrors.InvalidCost);
            }

            if (entry.ConditionNotes is { Length: > MaxNotesLength })
            {
                return CheckFail(ProductUnitErrors.NotesTooLong);
            }

            if (!seen.Add(serial1))
            {
                return CheckFail(ProductUnitErrors.RepeatedSerial(serial1));
            }

            if (serial2 is not null && !seen.Add(serial2))
            {
                return CheckFail(ProductUnitErrors.RepeatedSerial(serial2));
            }

            prepared.Add(new Prepared(entry, serial1, serial2));
        }

        return Result<IReadOnlyList<Prepared>>.Success(prepared);
    }

    private static bool IsAcceptable(string serial) =>
        serial.Length <= MaxSerialLength && SerialNumber.IsValid(serial);

    private sealed record Prepared(UnitEntry Entry, string Serial1, string? Serial2);
}
