namespace Elmahata.Application.Abstractions;

/// <summary>Where the current operation comes from.</summary>
public interface IRequestOrigin
{
    /// <summary>Null when the operation does not come from a network client.</summary>
    string? IpAddress { get; }
}
