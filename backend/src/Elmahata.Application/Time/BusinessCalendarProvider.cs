using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Settings;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Time;

/// <summary>
/// Builds the calendar from the general business day start hour. Branch values are not used,
/// so a day has the same limits in every branch and in the reports of all of them.
/// </summary>
public sealed class BusinessCalendarProvider : IBusinessCalendarProvider
{
    private const int DefaultStartHour = 0;
    private const int LastHourOfDay = 23;

    private readonly IAppDbContext _context;
    private readonly IClock _clock;

    public BusinessCalendarProvider(IAppDbContext context, IClock clock)
    {
        _context = context;
        _clock = clock;
    }

    public async Task<IBusinessCalendar> GetAsync(CancellationToken cancellationToken = default)
    {
        var value = await _context.AppSettings
            .AsNoTracking()
            .Where(setting => setting.BranchId == null && setting.Key == SettingKeys.BusinessDayStartHour)
            .Select(setting => setting.Value)
            .SingleOrDefaultAsync(cancellationToken);

        return new BusinessCalendar(_clock, ParseStartHour(value));
    }

    // A missing or unusable value means midnight.
    private static int ParseStartHour(string? value) =>
        byte.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var hour)
            && hour <= LastHourOfDay
                ? hour
                : DefaultStartHour;
}
