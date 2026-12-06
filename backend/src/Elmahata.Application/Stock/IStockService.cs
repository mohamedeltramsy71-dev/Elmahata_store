using Elmahata.Application.Common;

namespace Elmahata.Application.Stock;

/// <summary>
/// Every change of quantity and cost goes through here. It works inside the transaction of
/// the caller and throws when there is none, so a sale or a purchase and its stock are saved
/// together or not at all. A refused request changes nothing.
/// </summary>
public interface IStockService
{
    /// <summary>Stock going in or out: purchases, sales, returns, adjustments and counts.</summary>
    Task<Result<IReadOnlyList<StockMovementResult>>> MoveAsync(
        StockMoveRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Goods to storage or storage to goods, with the two sides linked.</summary>
    Task<Result<IReadOnlyList<StockMovementResult>>> TransferAsync(
        StockTransferRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Holds goods that are still on the shelf. Nothing is written to the ledger.</summary>
    Task<Result> ReserveAsync(
        StockReserveRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Lets held goods go back to being sellable.</summary>
    Task<Result> ReleaseAsync(
        StockReserveRequest request,
        CancellationToken cancellationToken = default);
}
