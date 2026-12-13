using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;

namespace Elmahata.Application.Finance;

public enum FinancePeriod { Day = 1, Week, Month, Year }

internal static class FinanceReportPeriods
{
    internal static readonly Error InvalidRange = Error.Validation("اختر فترة واحدة صالحة للتقرير.");

    internal static Result<UtcRange> Resolve(IBusinessCalendar calendar, DateOnly? from, DateOnly? to,
        FinancePeriod? period, DateOnly? periodDate)
    {
        if ((period.HasValue && (from.HasValue || to.HasValue)) || (!period.HasValue && periodDate.HasValue))
        {
            return Result<UtcRange>.Failure(InvalidRange);
        }

        var first = periodDate ?? from ?? to ?? calendar.Today;
        var last = to ?? first;
        if (first > last || first.Year < 2 || last.Year > 9998 || (period.HasValue && !Enum.IsDefined(period.Value)))
        {
            return Result<UtcRange>.Failure(InvalidRange);
        }

        var range = period switch
        {
            FinancePeriod.Day => calendar.GetDayRange(first),
            FinancePeriod.Week => calendar.GetWeekRange(first),
            FinancePeriod.Month => calendar.GetMonthRange(first.Year, first.Month),
            FinancePeriod.Year => calendar.GetYearRange(first.Year),
            _ => new UtcRange(calendar.GetDayRange(first).StartUtc, calendar.GetDayRange(last).EndUtc),
        };
        return Result<UtcRange>.Success(range);
    }
}
