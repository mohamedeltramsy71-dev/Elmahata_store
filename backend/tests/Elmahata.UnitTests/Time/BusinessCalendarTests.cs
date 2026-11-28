using Elmahata.Application.Time;
using Elmahata.UnitTests.Fakes;
using Shouldly;

namespace Elmahata.UnitTests.Time;

public class BusinessCalendarTests
{
    private static readonly TimeZoneInfo Cairo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Cairo");
    private static readonly DateOnly FirstTestedDay = new(2026, 1, 1);
    private static readonly DateOnly EndOfTestedDays = new(2028, 1, 1);

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(23)]
    public void Days_are_contiguous_and_match_their_business_date(int startHour)
    {
        var calendar = CreateCalendar(startHour);

        for (var date = FirstTestedDay; date < EndOfTestedDays; date = date.AddDays(1))
        {
            var range = calendar.GetDayRange(date);

            range.EndUtc.ShouldBe(calendar.GetDayRange(date.AddDays(1)).StartUtc);
            calendar.GetBusinessDate(range.StartUtc).ShouldBe(date);
            calendar.GetBusinessDate(range.EndUtc.AddTicks(-1)).ShouldBe(date);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(23)]
    public void Day_starts_at_the_configured_local_hour(int startHour)
    {
        var calendar = CreateCalendar(startHour);

        for (var date = FirstTestedDay; date < EndOfTestedDays; date = date.AddDays(1))
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(calendar.GetDayRange(date).StartUtc, Cairo);
            var requested = date.ToDateTime(new TimeOnly(startHour, 0));

            // A start time skipped by daylight saving moves forward by the skipped hour.
            var expected = Cairo.IsInvalidTime(requested) ? requested.AddHours(1) : requested;

            local.ShouldBe(expected);
        }
    }

    [Fact]
    public void Daylight_saving_changes_the_length_of_some_days()
    {
        var calendar = CreateCalendar(0);
        var lengths = new List<TimeSpan>();

        for (var date = FirstTestedDay; date < EndOfTestedDays; date = date.AddDays(1))
        {
            var range = calendar.GetDayRange(date);
            lengths.Add(range.EndUtc - range.StartUtc);
        }

        lengths.ShouldContain(TimeSpan.FromHours(23));
        lengths.ShouldContain(TimeSpan.FromHours(25));
        lengths.ShouldAllBe(length => length.TotalHours >= 23 && length.TotalHours <= 25);
    }

    [Theory]
    [InlineData(3, 59, 14)]
    [InlineData(4, 0, 15)]
    public void Time_before_the_start_hour_belongs_to_the_previous_day(int hour, int minute, int expectedDay)
    {
        var calendar = CreateCalendar(4);
        var local = new DateTime(2026, 1, 15, hour, minute, 0, DateTimeKind.Unspecified);
        var utc = TimeZoneInfo.ConvertTimeToUtc(local, Cairo);

        calendar.GetBusinessDate(utc).ShouldBe(new DateOnly(2026, 1, expectedDay));
    }

    [Fact]
    public void Today_follows_the_clock_in_cairo_time()
    {
        // 23:30 UTC is already the next day in Cairo.
        var clock = new FakeClock(new DateTime(2026, 1, 15, 23, 30, 0, DateTimeKind.Utc));
        var calendar = new BusinessCalendar(clock, 0);

        calendar.Today.ShouldBe(new DateOnly(2026, 1, 16));
    }

    [Theory]
    [InlineData(11, 28, 11, 28)]
    [InlineData(12, 4, 11, 28)]
    [InlineData(11, 27, 11, 21)]
    public void Week_starts_on_saturday(int month, int day, int startMonth, int startDay)
    {
        var calendar = CreateCalendar(0);
        var firstDay = new DateOnly(2026, startMonth, startDay);

        var week = calendar.GetWeekRange(new DateOnly(2026, month, day));

        week.StartUtc.ShouldBe(calendar.GetDayRange(firstDay).StartUtc);
        week.EndUtc.ShouldBe(calendar.GetDayRange(firstDay.AddDays(7)).StartUtc);
    }

    [Fact]
    public void Month_covers_its_first_to_last_day()
    {
        var calendar = CreateCalendar(0);

        var month = calendar.GetMonthRange(2026, 12);

        month.StartUtc.ShouldBe(calendar.GetDayRange(new DateOnly(2026, 12, 1)).StartUtc);
        month.EndUtc.ShouldBe(calendar.GetDayRange(new DateOnly(2027, 1, 1)).StartUtc);
    }

    [Fact]
    public void Year_covers_its_first_to_last_day()
    {
        var calendar = CreateCalendar(0);

        var year = calendar.GetYearRange(2026);

        year.StartUtc.ShouldBe(calendar.GetDayRange(new DateOnly(2026, 1, 1)).StartUtc);
        year.EndUtc.ShouldBe(calendar.GetDayRange(new DateOnly(2027, 1, 1)).StartUtc);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(24)]
    public void Start_hour_outside_the_day_is_rejected(int startHour)
    {
        Should.Throw<ArgumentOutOfRangeException>(() => CreateCalendar(startHour));
    }

    [Fact]
    public void Local_time_is_rejected()
    {
        var calendar = CreateCalendar(0);
        var local = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Local);

        Should.Throw<ArgumentException>(() => calendar.GetBusinessDate(local));
    }

    private static BusinessCalendar CreateCalendar(int startHour) =>
        new(new FakeClock(new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc)), startHour);
}
