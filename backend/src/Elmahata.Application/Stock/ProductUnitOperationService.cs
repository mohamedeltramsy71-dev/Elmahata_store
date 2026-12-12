using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Stock;

/// <summary>
/// Registering pieces and moving them between goods and storage, as asked for by a person. It
/// settles the branch and leaves the transaction to the caller, which is the idempotency filter
/// of the endpoint.
/// </summary>
public sealed class ProductUnitOperationService
{
    private readonly IProductUnitService _units;
    private readonly IStockService _stock;
    private readonly ISerialLock _serialLock;
    private readonly IAppDbContext _context;
    private readonly StockBranchResolver _branches;
    private readonly ICurrentUser _currentUser;

    public ProductUnitOperationService(
        IProductUnitService units,
        IStockService stock,
        ISerialLock serialLock,
        IAppDbContext context,
        StockBranchResolver branches,
        ICurrentUser currentUser)
    {
        _units = units;
        _stock = stock;
        _serialLock = serialLock;
        _context = context;
        _branches = branches;
        _currentUser = currentUser;
    }

    public async Task<Result<IReadOnlyList<RegisteredUnit>>> RegisterAsync(
        RegisterUnitsBody body,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(body);

        var branch = await _branches.ResolveAsync(body.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Result<IReadOnlyList<RegisteredUnit>>.Failure(branch.Error);
        }

        var entries = (body.Units ?? [])
            .Select(unit => new UnitEntry(
                unit.VariantId,
                unit.Serial1,
                unit.Serial2,
                unit.Condition,
                unit.UnitCost)
            {
                ConditionNotes = unit.ConditionNotes,
                WarrantyEndsAtUtc = unit.WarrantyEndsAtUtc,
            })
            .ToList();
        var reason = string.IsNullOrWhiteSpace(body.Reason) ? null : body.Reason.Trim();

        return await _units.RegisterAsync(
            new RegisterUnitsRequest(branch.Value, body.Type, body.Location, entries) { Reason = reason },
            cancellationToken);
    }

    public async Task<Result<RegisteredUnit>> MoveAsync(
        long id,
        MoveUnitRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.To is not (StockLocation.Goods or StockLocation.Storage))
        {
            return Result<RegisteredUnit>.Failure(StockErrors.InvalidLocation);
        }

        // The number is read once to be locked, and the piece is read again under the lock, so a
        // move that finished a moment ago is seen.
        var serial = await _context.ProductUnits
            .AsNoTracking()
            .IgnoreQueryFilters()
            .Where(item => item.Id == id)
            .Select(item => item.Serial1)
            .SingleOrDefaultAsync(cancellationToken);

        if (serial is null)
        {
            return Result<RegisteredUnit>.Failure(ProductUnitErrors.UnitNotFound);
        }

        await _serialLock.LockAsync([serial], cancellationToken);

        var unit = await _context.ProductUnits
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

        if (unit is null)
        {
            return Result<RegisteredUnit>.Failure(ProductUnitErrors.UnitNotFound);
        }

        if (!_currentUser.HasAllBranchAccess)
        {
            if (_currentUser.BranchId is not { } own)
            {
                return Result<RegisteredUnit>.Failure(StockErrors.NoBranch);
            }

            if (own != unit.BranchId)
            {
                return Result<RegisteredUnit>.Failure(StockErrors.OtherBranch);
            }
        }

        if (unit.Status != ProductUnitStatus.InStock)
        {
            return Result<RegisteredUnit>.Failure(ProductUnitErrors.NotInStock);
        }

        if (unit.Location == request.To)
        {
            return Result<RegisteredUnit>.Failure(StockErrors.SameLocation);
        }

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
        var moved = await _stock.TransferAsync(
            new StockTransferRequest(
                unit.BranchId,
                unit.Location,
                request.To,
                [new StockLine(unit.VariantId, 1) { Unit = unit }])
            {
                Reason = reason,
            },
            cancellationToken);

        if (moved.IsFailure)
        {
            return Result<RegisteredUnit>.Failure(moved.Error);
        }

        unit.Location = request.To;
        await _context.SaveChangesAsync(cancellationToken);

        return Result<RegisteredUnit>.Success(new RegisteredUnit(
            unit.Id,
            unit.VariantId,
            unit.Serial1,
            unit.Serial2,
            unit.Location,
            Reused: false,
            moved.Value[^1].MovementId));
    }
}
