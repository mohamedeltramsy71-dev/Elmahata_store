using Elmahata.Domain.Shifts;

namespace Elmahata.Application.Shifts;

/// <summary>Works out the money that should be in the drawer of a shift.</summary>
public interface IShiftCashCalculator
{
    Task<decimal> CalculateExpectedAsync(Shift shift, CancellationToken cancellationToken = default);
}
