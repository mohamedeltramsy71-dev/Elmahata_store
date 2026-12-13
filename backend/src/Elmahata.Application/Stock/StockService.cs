using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Common;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// Quantities and weighted average costs of every variant. A request is checked and worked out
/// on copies first, and only a request that passes in full is written, so a refusal leaves
/// nothing behind.
/// </summary>
public sealed class StockService : IStockService
{
    private const int MaxQuantity = 1_000_000;
    private const decimal MaxCost = 1_000_000_000m;

    private static readonly StockLocation[] BothLocations = [StockLocation.Goods, StockLocation.Storage];

    private readonly IAppDbContext _context;
    private readonly IStockRowLock _rowLock;
    private readonly IActivityLogger _activity;
    private readonly IClock _clock;
    private readonly ICurrentUser _currentUser;

    public StockService(
        IAppDbContext context,
        IStockRowLock rowLock,
        IActivityLogger activity,
        IClock clock,
        ICurrentUser currentUser)
    {
        _context = context;
        _rowLock = rowLock;
        _activity = activity;
        _clock = clock;
        _currentUser = currentUser;
    }

    private enum MoveKind
    {
        Invalid,
        CostedIn,
        In,
        Out,
    }

    public async Task<Result<IReadOnlyList<StockMovementResult>>> MoveAsync(
        StockMoveRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureTransaction();

        var kind = Classify(request.Type);

        if (kind == MoveKind.Invalid)
        {
            return Fail(StockErrors.InvalidType);
        }

        if (!Enum.IsDefined(request.Location))
        {
            return Fail(StockErrors.InvalidLocation);
        }

        bool saleReturn = request.Type == StockMovementType.SaleReturnIn;
        if (request.Location == StockLocation.Damaged && !saleReturn)
        {
            return Fail(StockErrors.InvalidLocation);
        }

        if (CheckLines(request.Lines, kind == MoveKind.CostedIn) is { } invalid)
        {
            return Fail(invalid);
        }

        if (await BreaksSerialTrackingAsync(request.Lines, cancellationToken, saleReturn))
        {
            return Fail(StockErrors.SerialTracked);
        }

        if (request.Location == StockLocation.Damaged)
        {
            return await ReceiveDamagedAsync(request, cancellationToken);
        }

        bool costed = kind == MoveKind.CostedIn || (saleReturn
            && request.Lines.Any(line => line.UnitCost.HasValue && !line.CostUnknown));

        // A count posts its own difference, so it is the one thing that moves a frozen variant.
        var frozenLocations = request.Type is StockMovementType.StocktakeIn or StockMovementType.StocktakeOut
            ? Array.Empty<StockLocation>()
            : new[] { request.Location };
        var prepared = await PrepareAsync(
            request.BranchId,
            request.Lines,
            costed ? BothLocations : new[] { request.Location },
            costed,
            frozenLocations,
            cancellationToken,
            includeRetiredVariants: saleReturn);

        if (prepared.IsFailure)
        {
            return Fail(prepared.Error);
        }

        var work = prepared.Value;
        var now = _clock.UtcNow;
        var movements = new List<StockMovement>();

        foreach (var line in request.Lines)
        {
            var state = work.States[line.VariantId];
            var change = kind == MoveKind.Out ? -line.Quantity : line.Quantity;
            var isOverride = false;
            decimal unitCost;
            bool costUnknown;

            if (kind == MoveKind.CostedIn || (saleReturn && line.UnitCost.HasValue && !line.CostUnknown))
            {
                unitCost = Money.Round4(line.UnitCost!.Value);
                costUnknown = false;
                state.Average = WeightedAverageCost.AfterReceipt(
                    state.Goods + state.Storage,
                    state.Average ?? 0m,
                    line.Quantity,
                    unitCost);
                state.CostChanged = true;

                if (request.Type == StockMovementType.PurchaseIn)
                {
                    state.LastPurchaseCost = unitCost;
                }
            }
            else
            {
                if (kind == MoveKind.Out && line.Quantity > state.Available(request.Location))
                {
                    // Only a sale of goods may go beyond what there is.
                    if (!(request.AllowBeyondStock
                        && request.Type == StockMovementType.SaleOut
                        && request.Location == StockLocation.Goods
                        && line.Unit is null
                        && state.Reserved == 0
                        && (long)state.Goods - line.Quantity >= int.MinValue))
                    {
                        return Fail(StockErrors.InsufficientStock);
                    }

                    isOverride = true;
                }

                (unitCost, costUnknown) = saleReturn && line.CostUnknown ? (0m, true) : CostOf(state, line.UnitCost);
            }

            if ((long)(request.Location == StockLocation.Goods ? state.Goods : state.Storage) + change > int.MaxValue)
            {
                return Fail(StockErrors.InvalidQuantity);
            }

            var after = state.Add(request.Location, change);
            movements.Add(NewMovement(
                request.BranchId,
                line.VariantId,
                request.Location,
                request.Type,
                change,
                after,
                unitCost,
                costUnknown,
                isOverride,
                now,
                request.Reason,
                source: request,
                unit: line.Unit,
                sourceLineId: line.SourceLineId));
        }

        var companyCosts = await CompanyCostsAsync(request.BranchId, work, cancellationToken);
        Apply(request.BranchId, work, companyCosts, now);
        await SaveMovementsAsync(movements, request.Reason, cancellationToken);

        return Result<IReadOnlyList<StockMovementResult>>.Success(ToResults(movements));
    }

    private async Task<Result<IReadOnlyList<StockMovementResult>>> ReceiveDamagedAsync(
        StockMoveRequest request, CancellationToken cancellationToken)
    {
        const decimal maxCarryingCost = 99_999_999_999_999.9999m;
        int[] ids = [.. request.Lines.Select(line => line.VariantId).Distinct()];
        if (!await _context.Branches.AnyAsync(branch => branch.Id == request.BranchId, cancellationToken))
        {
            return Fail(StockErrors.BranchNotFound);
        }

        if (await _context.ProductVariants.IgnoreQueryFilters().CountAsync(
            variant => ids.Contains(variant.Id), cancellationToken) != ids.Length)
        {
            return Fail(StockErrors.VariantNotFound);
        }

        await _rowLock.LockAsync(ids.Select(id => StockLockTarget.Damaged(id, request.BranchId)), cancellationToken);

        var levels = await _context.DamagedStockLevels.Where(level =>
            level.BranchId == request.BranchId && ids.Contains(level.VariantId))
            .ToDictionaryAsync(level => level.VariantId, cancellationToken);
        var movements = new List<StockMovement>();
        var totals = levels.ToDictionary(item => item.Key,
            item => (Quantity: (long)item.Value.Quantity, Cost: item.Value.CarryingCost));
        var now = _clock.UtcNow;

        foreach (var line in request.Lines)
        {
            var previous = totals.GetValueOrDefault(line.VariantId);
            bool unknown = line.CostUnknown || !line.UnitCost.HasValue;
            decimal cost = unknown ? 0m : Money.Round4(line.UnitCost!.Value);
            long quantity = previous.Quantity + line.Quantity;
            decimal carryingCost = previous.Cost + (cost * line.Quantity);
            if (quantity > int.MaxValue || carryingCost > maxCarryingCost)
            {
                return Fail(StockErrors.InvalidQuantity);
            }

            totals[line.VariantId] = (quantity, carryingCost);
            movements.Add(NewMovement(request.BranchId, line.VariantId, StockLocation.Damaged,
                StockMovementType.SaleReturnIn, line.Quantity, (int)quantity, cost, unknown,
                isOverride: false, now, request.Reason, source: request, unit: line.Unit, sourceLineId: line.SourceLineId));
        }

        foreach (var (id, total) in totals)
        {
            if (!levels.TryGetValue(id, out var level))
            {
                level = new DamagedStockLevel { VariantId = id, BranchId = request.BranchId };
                _context.DamagedStockLevels.Add(level);
            }

            level.Quantity = (int)total.Quantity;
            level.CarryingCost = total.Cost;
        }

        await SaveMovementsAsync(movements, request.Reason, cancellationToken);
        return Result<IReadOnlyList<StockMovementResult>>.Success(ToResults(movements));
    }

    public async Task<Result<IReadOnlyList<StockMovementResult>>> TransferAsync(
        StockTransferRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureTransaction();

        if (request.From is not (StockLocation.Goods or StockLocation.Storage)
            || request.To is not (StockLocation.Goods or StockLocation.Storage))
        {
            return Fail(StockErrors.InvalidLocation);
        }

        if (request.From == request.To)
        {
            return Fail(StockErrors.SameLocation);
        }

        if (CheckLines(request.Lines, needCost: false) is { } invalid)
        {
            return Fail(invalid);
        }

        if (await BreaksSerialTrackingAsync(request.Lines, cancellationToken))
        {
            return Fail(StockErrors.SerialTracked);
        }

        var prepared = await PrepareAsync(
            request.BranchId,
            request.Lines,
            BothLocations,
            costed: false,
            BothLocations,
            cancellationToken);

        if (prepared.IsFailure)
        {
            return Fail(prepared.Error);
        }

        var work = prepared.Value;
        var now = _clock.UtcNow;
        var group = Guid.NewGuid();
        var movements = new List<StockMovement>();

        foreach (var line in request.Lines)
        {
            var state = work.States[line.VariantId];

            if (line.Quantity > state.Available(request.From))
            {
                return Fail(StockErrors.InsufficientStock);
            }

            var (unitCost, costUnknown) = CostOf(state, unitCost: null);
            var afterOut = state.Add(request.From, -line.Quantity);
            var afterIn = state.Add(request.To, line.Quantity);
            movements.Add(NewMovement(
                request.BranchId,
                line.VariantId,
                request.From,
                StockMovementType.TransferOut,
                -line.Quantity,
                afterOut,
                unitCost,
                costUnknown,
                isOverride: false,
                now,
                request.Reason,
                group,
                unit: line.Unit));
            movements.Add(NewMovement(
                request.BranchId,
                line.VariantId,
                request.To,
                StockMovementType.TransferIn,
                line.Quantity,
                afterIn,
                unitCost,
                costUnknown,
                isOverride: false,
                now,
                request.Reason,
                group,
                unit: line.Unit));
        }

        Apply(request.BranchId, work, new Dictionary<int, decimal>(), now);
        await SaveMovementsAsync(movements, request.Reason, cancellationToken);

        return Result<IReadOnlyList<StockMovementResult>>.Success(ToResults(movements));
    }

    public Task<Result> ReserveAsync(StockReserveRequest request, CancellationToken cancellationToken = default) =>
        ChangeReservationAsync(request, hold: true, cancellationToken);

    public Task<Result> ReleaseAsync(StockReserveRequest request, CancellationToken cancellationToken = default) =>
        ChangeReservationAsync(request, hold: false, cancellationToken);

    private static MoveKind Classify(StockMovementType type) => type switch
    {
        StockMovementType.OpeningBalance or StockMovementType.PurchaseIn => MoveKind.CostedIn,
        StockMovementType.SaleReturnIn
            or StockMovementType.AdjustmentIn
            or StockMovementType.StocktakeIn => MoveKind.In,
        StockMovementType.SaleOut
            or StockMovementType.PurchaseReturnOut
            or StockMovementType.AdjustmentOut
            or StockMovementType.StocktakeOut => MoveKind.Out,
        _ => MoveKind.Invalid,
    };

    private static Result<IReadOnlyList<StockMovementResult>> Fail(Error error) =>
        Result<IReadOnlyList<StockMovementResult>>.Failure(error);

    private static Error? CheckLines(IReadOnlyList<StockLine>? lines, bool needCost)
    {
        if (lines is null || lines.Count == 0)
        {
            return StockErrors.NoLines;
        }

        foreach (var line in lines)
        {
            if (line.Quantity is <= 0 or > MaxQuantity)
            {
                return StockErrors.InvalidQuantity;
            }

            if (line.Unit is not null && line.Quantity != 1)
            {
                return StockErrors.InvalidQuantity;
            }

            if (line.UnitCost is < 0 or > MaxCost)
            {
                return StockErrors.InvalidCost;
            }

            if (needCost && line.UnitCost is null)
            {
                return StockErrors.CostRequired;
            }
        }

        return null;
    }

    // The cost given by the caller, or else the average of the branch. Without either it is unknown.
    private static (decimal UnitCost, bool CostUnknown) CostOf(VariantState state, decimal? unitCost)
    {
        if (unitCost is { } given)
        {
            return (Money.Round4(given), false);
        }

        return state.Average is { } average ? (average, false) : (0m, true);
    }

    private static StockMovementResult[] ToResults(List<StockMovement> movements) =>
        [.. movements.Select(movement => new StockMovementResult(
            movement.Id,
            movement.VariantId,
            movement.Location,
            movement.Type,
            movement.QuantityChange,
            movement.QuantityAfter,
            movement.UnitCost,
            movement.CostUnknown,
            movement.IsNegativeOverride))];

    private StockMovement NewMovement(
        int branchId,
        int variantId,
        StockLocation location,
        StockMovementType type,
        int change,
        int after,
        decimal unitCost,
        bool costUnknown,
        bool isOverride,
        DateTime now,
        string? reason,
        Guid? group = null,
        StockMoveRequest? source = null,
        ProductUnit? unit = null,
        long? sourceLineId = null) =>
        new()
        {
            SourceType = source?.SourceType,
            SourceId = source?.SourceId,
            SourceLineId = sourceLineId ?? source?.SourceLineId,
            ShiftId = source?.ShiftId,
            ImportBatchId = source?.ImportBatchId,
            VariantId = variantId,
            BranchId = branchId,
            Location = location,
            Type = type,
            QuantityChange = change,
            QuantityAfter = after,
            UnitCost = unitCost,
            CostUnknown = costUnknown,
            IsNegativeOverride = isOverride,
            TransferGroupId = group,
            ProductUnit = unit,
            Reason = reason,
            CreatedAtUtc = now,
            CreatedById = _currentUser.UserId,
        };

    // A variant followed by serial numbers changes only with its pieces, never by a bare quantity.
    private async Task<bool> BreaksSerialTrackingAsync(
        IReadOnlyList<StockLine> lines,
        CancellationToken cancellationToken,
        bool includeRetiredVariants = false)
    {
        var ids = lines.Where(line => line.Unit is null).Select(line => line.VariantId).Distinct().ToList();

        var variants = includeRetiredVariants ? _context.ProductVariants.IgnoreQueryFilters() : _context.ProductVariants;
        return ids.Count > 0
            && await variants.AnyAsync(
                variant => ids.Contains(variant.Id) && variant.Product.IsSerialTracked,
                cancellationToken);
    }

    private void EnsureTransaction()
    {
        if (_context.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Stock changes must run inside a transaction.");
        }
    }

    private async Task<Result> ChangeReservationAsync(
        StockReserveRequest request,
        bool hold,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        EnsureTransaction();

        if (CheckLines(request.Lines, needCost: false) is { } invalid)
        {
            return Result.Failure(invalid);
        }

        var prepared = await PrepareAsync(
            request.BranchId,
            request.Lines,
            [StockLocation.Goods],
            costed: false,
            [StockLocation.Goods],
            cancellationToken,
            includeRetiredVariants: !hold);

        if (prepared.IsFailure)
        {
            return Result.Failure(prepared.Error);
        }

        var work = prepared.Value;

        foreach (var line in request.Lines)
        {
            var state = work.States[line.VariantId];

            if (hold && line.Quantity > state.Available(StockLocation.Goods))
            {
                return Result.Failure(StockErrors.InsufficientStock);
            }

            if (!hold && line.Quantity > state.Reserved)
            {
                return Result.Failure(StockErrors.NotEnoughReserved);
            }

            state.Reserved += hold ? line.Quantity : -line.Quantity;
            state.GoodsChanged = true;
        }

        Apply(request.BranchId, work, new Dictionary<int, decimal>(), _clock.UtcNow);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    // Checks the branch and the variants, takes the locks, then reads what the request works on.
    private async Task<Result<Work>> PrepareAsync(
        int branchId,
        IReadOnlyList<StockLine> lines,
        StockLocation[] locations,
        bool costed,
        StockLocation[] frozenLocations,
        CancellationToken cancellationToken,
        bool includeRetiredVariants = false)
    {
        if (!await _context.Branches.AnyAsync(branch => branch.Id == branchId, cancellationToken))
        {
            return Result<Work>.Failure(StockErrors.BranchNotFound);
        }

        var ids = lines.Select(line => line.VariantId).Distinct().ToList();
        var variantsQuery = includeRetiredVariants ? _context.ProductVariants.IgnoreQueryFilters() : _context.ProductVariants;
        var variants = await variantsQuery.Where(variant => ids.Contains(variant.Id))
            .ToListAsync(cancellationToken);

        if (variants.Count != ids.Count)
        {
            return Result<Work>.Failure(StockErrors.VariantNotFound);
        }

        await _rowLock.LockAsync(Targets(branchId, ids, locations, costed), cancellationToken);

        if (frozenLocations.Length > 0
            && await _context.StockCountLines.IgnoreQueryFilters().AnyAsync(
                line => ids.Contains(line.VariantId)
                    && line.StockCount.BranchId == branchId
                    && frozenLocations.Contains(line.StockCount.Location)
                    && line.StockCount.Status == StockCountStatus.Counting,
                cancellationToken))
        {
            return Result<Work>.Failure(StockErrors.Frozen);
        }

        var goods = await _context.StockLevels
            .IgnoreQueryFilters()
            .Where(level => level.BranchId == branchId && ids.Contains(level.VariantId))
            .ToListAsync(cancellationToken);
        var storage = await _context.StorageLevels
            .IgnoreQueryFilters()
            .Where(level => level.BranchId == branchId && ids.Contains(level.VariantId))
            .ToListAsync(cancellationToken);
        var costs = await _context.VariantBranchCosts
            .IgnoreQueryFilters()
            .Where(cost => cost.BranchId == branchId && ids.Contains(cost.VariantId))
            .ToListAsync(cancellationToken);
        var company = costed
            ? await _context.VariantCosts.IgnoreQueryFilters()
                .Where(cost => ids.Contains(cost.VariantId))
                .ToListAsync(cancellationToken)
            : new List<VariantCost>();

        var states = ids.ToDictionary(
            id => id,
            id => new VariantState(
                id,
                goods.SingleOrDefault(level => level.VariantId == id),
                storage.SingleOrDefault(level => level.VariantId == id),
                costs.SingleOrDefault(cost => cost.VariantId == id)));

        return Result<Work>.Success(new Work(
            states,
            variants.ToDictionary(variant => variant.Id),
            company.ToDictionary(cost => cost.VariantId)));
    }

    private static List<StockLockTarget> Targets(
        int branchId,
        List<int> variantIds,
        StockLocation[] locations,
        bool costed)
    {
        var targets = new List<StockLockTarget>();

        foreach (var variantId in variantIds)
        {
            foreach (var location in locations)
            {
                targets.Add(location == StockLocation.Goods
                    ? StockLockTarget.Goods(variantId, branchId)
                    : StockLockTarget.Storage(variantId, branchId));
            }

            if (costed)
            {
                targets.Add(StockLockTarget.BranchCost(variantId, branchId));
                targets.Add(StockLockTarget.CompanyCost(variantId));
            }
        }

        return targets;
    }

    // The average of the company counts what every branch has, the other branches as they are saved.
    private async Task<Dictionary<int, decimal>> CompanyCostsAsync(
        int branchId,
        Work work,
        CancellationToken cancellationToken)
    {
        var result = new Dictionary<int, decimal>();
        var changed = work.States.Values
            .Where(state => state.CostChanged)
            .Select(state => state.VariantId)
            .ToList();

        if (changed.Count == 0)
        {
            return result;
        }

        var goods = await _context.StockLevels
            .IgnoreQueryFilters()
            .Where(level => level.BranchId != branchId && changed.Contains(level.VariantId))
            .Select(level => new { level.VariantId, level.BranchId, level.Quantity })
            .ToListAsync(cancellationToken);
        var storage = await _context.StorageLevels
            .IgnoreQueryFilters()
            .Where(level => level.BranchId != branchId && changed.Contains(level.VariantId))
            .Select(level => new { level.VariantId, level.BranchId, level.Quantity })
            .ToListAsync(cancellationToken);
        var costs = await _context.VariantBranchCosts
            .IgnoreQueryFilters()
            .Where(cost => cost.BranchId != branchId && changed.Contains(cost.VariantId))
            .Select(cost => new { cost.VariantId, cost.BranchId, cost.AverageCost })
            .ToListAsync(cancellationToken);

        foreach (var id in changed)
        {
            var state = work.States[id];
            var branches = new List<(int Quantity, decimal AverageCost)>();

            if (state.Average is { } own)
            {
                branches.Add((state.Goods + state.Storage, own));
            }

            foreach (var cost in costs.Where(item => item.VariantId == id))
            {
                var quantity = goods
                        .Where(item => item.VariantId == id && item.BranchId == cost.BranchId)
                        .Sum(item => item.Quantity)
                    + storage
                        .Where(item => item.VariantId == id && item.BranchId == cost.BranchId)
                        .Sum(item => item.Quantity);
                branches.Add((quantity, cost.AverageCost));
            }

            if (WeightedAverageCost.ForCompany(branches) is { } company)
            {
                result[id] = company;
            }
        }

        return result;
    }

    // Only called once every line has passed.
    private void Apply(int branchId, Work work, Dictionary<int, decimal> companyCosts, DateTime now)
    {
        foreach (var state in work.States.Values)
        {
            if (state.GoodsChanged)
            {
                var row = state.GoodsRow;

                if (row is null)
                {
                    row = new StockLevel { VariantId = state.VariantId, BranchId = branchId };
                    _context.StockLevels.Add(row);
                }

                row.Quantity = state.Goods;
                row.ReservedQuantity = state.Reserved;
                row.UpdatedAtUtc = now;
            }

            if (state.StorageChanged)
            {
                var row = state.StorageRow;

                if (row is null)
                {
                    row = new StorageLevel { VariantId = state.VariantId, BranchId = branchId };
                    _context.StorageLevels.Add(row);
                }

                row.Quantity = state.Storage;
                row.UpdatedAtUtc = now;
            }

            if (state.CostChanged)
            {
                var row = state.CostRow;

                if (row is null)
                {
                    row = new VariantBranchCost { VariantId = state.VariantId, BranchId = branchId };
                    _context.VariantBranchCosts.Add(row);
                }

                row.AverageCost = state.Average!.Value;
                row.UpdatedAtUtc = now;
            }

            if (state.LastPurchaseCost is { } lastCost)
            {
                work.Variants[state.VariantId].LastPurchaseCost = lastCost;
            }
        }

        foreach (var (variantId, average) in companyCosts)
        {
            if (!work.Company.TryGetValue(variantId, out var row))
            {
                row = new VariantCost { VariantId = variantId };
                _context.VariantCosts.Add(row);
            }

            row.AverageCost = average;
            row.UpdatedAtUtc = now;
        }
    }

    private async Task SaveMovementsAsync(
        List<StockMovement> movements,
        string? reason,
        CancellationToken cancellationToken)
    {
        _context.StockMovements.AddRange(movements);
        await _context.SaveChangesAsync(cancellationToken);

        var recorded = false;

        // The records need the ids of the movements, so they are saved after them.
        foreach (var movement in movements)
        {
            var action = movement.IsNegativeOverride
                ? ActivityActions.StockSoldBeyondStock
                : movement.Type switch
                {
                    StockMovementType.AdjustmentIn or StockMovementType.AdjustmentOut => ActivityActions.StockAdjusted,
                    StockMovementType.TransferOut => ActivityActions.StockTransferred,
                    _ => null,
                };

            if (action is not null)
            {
                Record(action, movement, reason);
                recorded = true;
            }
        }

        if (recorded)
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
    }

    private void Record(string action, StockMovement movement, string? reason) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.StockMovement,
            movement.Id.ToString(CultureInfo.InvariantCulture))
        {
            NewValues = new StockMovementSnapshot(
                movement.VariantId,
                movement.BranchId,
                movement.Location,
                movement.QuantityChange,
                movement.QuantityAfter,
                movement.UnitCost,
                movement.TransferGroupId),
            Reason = reason,
        });

    private sealed record Work(
        Dictionary<int, VariantState> States,
        Dictionary<int, ProductVariant> Variants,
        Dictionary<int, VariantCost> Company);

    private sealed record StockMovementSnapshot(
        int VariantId,
        int BranchId,
        StockLocation Location,
        int QuantityChange,
        int QuantityAfter,
        decimal UnitCost,
        Guid? TransferGroupId);

    // The numbers of one variant in one branch while a request is being worked out.
    private sealed class VariantState
    {
        public VariantState(int variantId, StockLevel? goods, StorageLevel? storage, VariantBranchCost? cost)
        {
            VariantId = variantId;
            GoodsRow = goods;
            StorageRow = storage;
            CostRow = cost;
            Goods = goods?.Quantity ?? 0;
            Reserved = goods?.ReservedQuantity ?? 0;
            Storage = storage?.Quantity ?? 0;
            Average = cost?.AverageCost;
        }

        public int VariantId { get; }

        public StockLevel? GoodsRow { get; }

        public StorageLevel? StorageRow { get; }

        public VariantBranchCost? CostRow { get; }

        public int Goods { get; private set; }

        public int Reserved { get; set; }

        public int Storage { get; private set; }

        public decimal? Average { get; set; }

        public decimal? LastPurchaseCost { get; set; }

        public bool GoodsChanged { get; set; }

        public bool StorageChanged { get; private set; }

        public bool CostChanged { get; set; }

        // Goods held for website orders cannot be sold.
        public int Available(StockLocation location) =>
            location == StockLocation.Goods ? Goods - Reserved : Storage;

        public int Add(StockLocation location, int change)
        {
            if (location == StockLocation.Goods)
            {
                Goods += change;
                GoodsChanged = true;

                return Goods;
            }

            Storage += change;
            StorageChanged = true;

            return Storage;
        }
    }
}
