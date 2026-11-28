namespace Elmahata.Application.Abstractions;

/// <summary>
/// Converts between UTC and the shop's business dates in Cairo time.
/// Ranges are returned in UTC, ready to be used in queries.
/// </summary>
public interface IBusinessCalendar
{
    /// <summary>The business date right now.</summary>
    DateOnly Today { get; }

    DateOnly GetBusinessDate(DateTime utc);

    UtcRange GetDayRange(DateOnly date);

    /// <summary>The week that contains the given date.</summary>
    UtcRange GetWeekRange(DateOnly date);

    UtcRange GetMonthRange(int year, int month);

    UtcRange GetYearRange(int year);
}
