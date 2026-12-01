using Elmahata.Domain.Shifts;

namespace Elmahata.Application.Shifts;

/// <summary>
/// Temporary: the expected amount is the opening amount, because nothing moves money yet.
/// Cash sales, returns, expenses, deposits and withdrawals of the shift are added with
/// groups 4 and 5, and this class is replaced then.
/// </summary>
public sealed class OpeningShiftCashCalculator : IShiftCashCalculator
{
    public Task<decimal> CalculateExpectedAsync(
        Shift shift,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(shift);

        return Task.FromResult(shift.OpeningCash);
    }
}
