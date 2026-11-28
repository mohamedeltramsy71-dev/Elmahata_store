namespace Elmahata.Application.Abstractions;

/// <summary>A period in UTC. The start is included and the end is excluded.</summary>
public readonly record struct UtcRange(DateTime StartUtc, DateTime EndUtc);
