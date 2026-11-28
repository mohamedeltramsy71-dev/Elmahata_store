using System.Reflection;
using Elmahata.Application.Common;
using Elmahata.Domain.Common;
using Elmahata.Infrastructure.Time;

namespace Elmahata.ArchitectureTests.Support;

/// <summary>The production assemblies, one per layer.</summary>
internal static class Layers
{
    public const string ApplicationName = "Elmahata.Application";
    public const string InfrastructureName = "Elmahata.Infrastructure";
    public const string ApiName = "Elmahata.API";

    public static readonly Assembly Domain = typeof(Money).Assembly;
    public static readonly Assembly Application = typeof(Result).Assembly;
    public static readonly Assembly Infrastructure = typeof(SystemClock).Assembly;
    public static readonly Assembly Api = Assembly.Load(ApiName);

    public static readonly IReadOnlyList<Assembly> All = [Domain, Application, Infrastructure, Api];
}
