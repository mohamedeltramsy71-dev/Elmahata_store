namespace Elmahata.Application.Abstractions;

/// <summary>The only source of the current time.</summary>
public interface IClock
{
    DateTime UtcNow { get; }
}
