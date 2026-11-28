using Elmahata.Application.Abstractions;

namespace Elmahata.Infrastructure.Time;

/// <summary>The only type allowed to read the machine clock.</summary>
public sealed class SystemClock : IClock
{
    public DateTime UtcNow => DateTime.UtcNow;
}
