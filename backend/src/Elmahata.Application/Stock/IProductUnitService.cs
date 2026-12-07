using Elmahata.Application.Common;

namespace Elmahata.Application.Stock;

/// <summary>
/// Registers pieces that are followed by serial number. The pieces, the quantity and the
/// average cost are saved together inside the transaction of the caller, and the call throws
/// when there is none. A refused request changes nothing.
/// </summary>
public interface IProductUnitService
{
    Task<Result<IReadOnlyList<RegisteredUnit>>> RegisterAsync(
        RegisterUnitsRequest request,
        CancellationToken cancellationToken = default);
}
