namespace Elmahata.API.Security;

/// <summary>Marks an endpoint that works while the user still has a temporary password.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
public sealed class AllowBeforePasswordChangeAttribute : Attribute
{
}
