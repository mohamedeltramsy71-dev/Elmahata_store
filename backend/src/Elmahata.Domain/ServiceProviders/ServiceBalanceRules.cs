using Elmahata.Domain.Sales;

namespace Elmahata.Domain.ServiceProviders;

public sealed record ServiceDayCorrection(ServiceDayClosure Day, ServiceDayClosure? FollowingDay);

public static class ServiceBalanceRules
{
    public static ServiceDayBalance PreviewDay(
        DateOnly businessDate, DateOnly currentBusinessDate, DateOnly startDate, decimal initialBalance,
        decimal netTopUps, ServiceDayClosure? previousDay = null, DateOnly? retiredOn = null)
    {
        if (businessDate < startDate || businessDate > currentBusinessDate || businessDate > retiredOn)
        {
            throw new ArgumentOutOfRangeException(nameof(businessDate), "Expected a business date within the active period.");
        }

        if (businessDate == startDate)
        {
            return new ServiceDayBalance(businessDate, initialBalance, netTopUps);
        }

        // Only the previous business date's reading can serve as the opening.
        var opening = previousDay?.BusinessDate == businessDate.AddDays(-1) ? previousDay.ClosingBalance : (decimal?)null;
        return new ServiceDayBalance(businessDate, opening, netTopUps);
    }

    public static decimal RecordTopUp(decimal amount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(amount);
        return SalesMoney.Amount(amount, nameof(amount));
    }

    public static decimal CorrectNetTopUps(decimal netTopUps, decimal? originalTopUp, decimal? newTopUp)
    {
        if (originalTopUp is null && newTopUp is null)
        {
            throw new ArgumentException("Provide a top-up to reverse or add.");
        }

        var current = SalesMoney.Amount(netTopUps, nameof(netTopUps));
        var reversed = originalTopUp is { } original ? RecordTopUp(original) : 0m;
        var added = newTopUp is { } replacement ? RecordTopUp(replacement) : 0m;
        var remaining = SalesMoney.Amount(current - reversed, nameof(originalTopUp));
        return SalesMoney.Amount(remaining + added, nameof(netTopUps));
    }

    public static ServiceDayCorrection CorrectClosedDay(
        ServiceDayClosure day, decimal netTopUps, decimal closingBalance,
        ServiceDayClosure? followingDay = null, DateOnly? retiredOn = null)
    {
        ArgumentNullException.ThrowIfNull(day);
        SalesMoney.Amount(netTopUps, nameof(netTopUps));

        if (netTopUps == day.NetTopUps && closingBalance == day.ClosingBalance)
        {
            throw new InvalidOperationException("The correction must change the top-ups or closing reading.");
        }
        if (followingDay is not null && followingDay.BusinessDate.DayNumber - day.BusinessDate.DayNumber != 1)
        {
            throw new ArgumentException("Expected the closure for the next business date.", nameof(followingDay));
        }
        if (day.BusinessDate == retiredOn && closingBalance != 0m)
        {
            throw new InvalidOperationException("The retirement-day closing balance must remain zero.");
        }

        var corrected = new ServiceDayClosure(day.BusinessDate, day.OpeningBalance, netTopUps, closingBalance);
        var correctedFollowingDay = followingDay is not null && closingBalance != day.ClosingBalance
            ? new ServiceDayClosure(followingDay.BusinessDate, closingBalance, followingDay.NetTopUps, followingDay.ClosingBalance)
            : null;

        return new ServiceDayCorrection(corrected, correctedFollowingDay);
    }
}
