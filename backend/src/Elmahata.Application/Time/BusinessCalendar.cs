using Elmahata.Application.Abstractions;

namespace Elmahata.Application.Time;

/// <summary>
/// Business calendar based on Cairo time, including daylight saving transitions.
/// A business day starts at the configured local hour, and a week starts on Saturday.
/// </summary>
public sealed class BusinessCalendar : IBusinessCalendar
{
    private const string IanaTimeZoneId = "Africa/Cairo";
    private const string WindowsTimeZoneId = "Egypt Standard Time";
    private const DayOfWeek FirstDayOfWeek = DayOfWeek.Saturday;
    private const int DaysPerWeek = 7;
    private const int LastHourOfDay = 23;

    private static readonly TimeZoneInfo CairoTimeZone = ResolveCairoTimeZone();

    private readonly IClock _clock;
    private readonly TimeOnly _dayStart;

    public BusinessCalendar(IClock clock, int dayStartHour)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentOutOfRangeException.ThrowIfNegative(dayStartHour);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(dayStartHour, LastHourOfDay);

        _clock = clock;
        _dayStart = new TimeOnly(dayStartHour, 0);
    }

    public DateOnly Today => GetBusinessDate(_clock.UtcNow);

    public DateOnly GetBusinessDate(DateTime utc)
    {
        if (utc.Kind == DateTimeKind.Local)
        {
            throw new ArgumentException("The value must be in UTC.", nameof(utc));
        }

        var instant = DateTime.SpecifyKind(utc, DateTimeKind.Utc);
        var local = TimeZoneInfo.ConvertTimeFromUtc(instant, CairoTimeZone);
        var date = DateOnly.FromDateTime(local);

        if (instant < GetDayStartUtc(date))
        {
            return date.AddDays(-1);
        }

        return instant < GetDayStartUtc(date.AddDays(1)) ? date : date.AddDays(1);
    }

    public UtcRange GetDayRange(DateOnly date) => GetRange(date, date.AddDays(1));

    public UtcRange GetWeekRange(DateOnly date)
    {
        var daysSinceStart = ((int)date.DayOfWeek - (int)FirstDayOfWeek + DaysPerWeek) % DaysPerWeek;
        var firstDay = date.AddDays(-daysSinceStart);

        return GetRange(firstDay, firstDay.AddDays(DaysPerWeek));
    }

    public UtcRange GetMonthRange(int year, int month)
    {
        var firstDay = new DateOnly(year, month, 1);

        return GetRange(firstDay, firstDay.AddMonths(1));
    }

    public UtcRange GetYearRange(int year)
    {
        var firstDay = new DateOnly(year, 1, 1);

        return GetRange(firstDay, firstDay.AddYears(1));
    }

    private static TimeZoneInfo ResolveCairoTimeZone() =>
        TimeZoneInfo.TryFindSystemTimeZoneById(IanaTimeZoneId, out var timeZone)
            ? timeZone
            : TimeZoneInfo.FindSystemTimeZoneById(WindowsTimeZoneId);

    private UtcRange GetRange(DateOnly firstDay, DateOnly dayAfterLast) =>
        new(GetDayStartUtc(firstDay), GetDayStartUtc(dayAfterLast));

    private DateTime GetDayStartUtc(DateOnly date)
    {
        var local = date.ToDateTime(_dayStart, DateTimeKind.Unspecified);

        // Clocks jumped forward over this time: the day starts at the first time that exists.
        while (CairoTimeZone.IsInvalidTime(local))
        {
            local = local.AddMinutes(1);
        }

        // Clocks went back and this time happens twice: the larger offset is the first occurrence.
        var offset = CairoTimeZone.IsAmbiguousTime(local)
            ? CairoTimeZone.GetAmbiguousTimeOffsets(local).Max()
            : CairoTimeZone.GetUtcOffset(local);

        return DateTime.SpecifyKind(local - offset, DateTimeKind.Utc);
    }
}
