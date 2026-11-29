namespace Elmahata.API.Versioning;

/// <summary>Marks an endpoint that also answers clients that are too old.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
internal sealed class AllowAnyClientVersionAttribute : Attribute
{
}
