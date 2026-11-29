using System.Text.RegularExpressions;

namespace Elmahata.API.Common;

/// <summary>Turns a controller name such as ActivityLogs into the route segment activity-logs.</summary>
public sealed partial class KebabCaseParameterTransformer : IOutboundParameterTransformer
{
    public string? TransformOutbound(object? value) =>
        value?.ToString() is { } name
            ? WordBoundary().Replace(name, "-").ToLowerInvariant()
            : null;

    [GeneratedRegex("(?<=[a-z0-9])(?=[A-Z])")]
    private static partial Regex WordBoundary();
}
