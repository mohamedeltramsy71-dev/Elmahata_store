namespace Elmahata.Application.Abstractions;

/// <summary>Gives the business calendar that follows the current settings.</summary>
public interface IBusinessCalendarProvider
{
    /// <summary>
    /// The setting is read on every call, so a change applies from the next request.
    /// </summary>
    Task<IBusinessCalendar> GetAsync(CancellationToken cancellationToken = default);
}
