using Elmahata.Application.Catalog;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;

namespace Elmahata.Application.Stock;

/// <summary>
/// The adjustment and the transfer asked for by a person at the counter. It settles the branch
/// and leaves the transaction to the caller, which is the idempotency filter of the endpoint:
/// the stock and the key it stores are kept together, or neither is.
/// </summary>
public sealed class StockOperationService
{
    private readonly IStockService _stock;
    private readonly StockBranchResolver _branches;
    private readonly CatalogAccess _access;

    public StockOperationService(
        IStockService stock,
        StockBranchResolver branches,
        CatalogAccess access)
    {
        _stock = stock;
        _branches = branches;
        _access = access;
    }

    public async Task<Result<IReadOnlyList<StockOperationLine>>> AdjustAsync(
        AdjustStockRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!Enum.IsDefined(request.Direction))
        {
            return Fail(StockErrors.InvalidType);
        }

        var branch = await _branches.ResolveAsync(request.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Fail(branch.Error);
        }

        var type = request.Direction == AdjustDirection.Increase
            ? StockMovementType.AdjustmentIn
            : StockMovementType.AdjustmentOut;

        return await RunAsync(
            service => service.MoveAsync(
                new StockMoveRequest(
                    branch.Value,
                    type,
                    request.Location,
                    [new StockLine(request.VariantId, request.Quantity)])
                {
                    Reason = request.Reason.Trim(),
                },
                cancellationToken),
            cancellationToken);
    }

    public async Task<Result<IReadOnlyList<StockOperationLine>>> TransferAsync(
        TransferStockRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var branch = await _branches.ResolveAsync(request.BranchId, cancellationToken);

        if (branch.IsFailure)
        {
            return Fail(branch.Error);
        }

        var reason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();

        return await RunAsync(
            service => service.TransferAsync(
                new StockTransferRequest(
                    branch.Value,
                    request.From,
                    request.To,
                    [new StockLine(request.VariantId, request.Quantity)])
                {
                    Reason = reason,
                },
                cancellationToken),
            cancellationToken);
    }

    private static Result<IReadOnlyList<StockOperationLine>> Fail(Error error) =>
        Result<IReadOnlyList<StockOperationLine>>.Failure(error);

    private async Task<Result<IReadOnlyList<StockOperationLine>>> RunAsync(
        Func<IStockService, Task<Result<IReadOnlyList<StockMovementResult>>>> action,
        CancellationToken cancellationToken)
    {
        var result = await action(_stock);

        if (result.IsFailure)
        {
            return Fail(result.Error);
        }

        var withCost = await _access.HasAsync(ProductReader.ViewCostPermission, cancellationToken);

        IReadOnlyList<StockOperationLine> lines = result.Value
            .Select(line => new StockOperationLine(
                line.MovementId,
                line.VariantId,
                line.Location,
                line.Type,
                line.QuantityChange,
                line.QuantityAfter,
                withCost ? line.UnitCost : null))
            .ToList();

        return Result<IReadOnlyList<StockOperationLine>>.Success(lines);
    }
}
