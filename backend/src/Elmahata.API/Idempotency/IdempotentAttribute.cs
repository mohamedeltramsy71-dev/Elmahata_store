using Microsoft.AspNetCore.Mvc;

namespace Elmahata.API.Idempotency;

/// <summary>
/// For an operation that must not happen twice. The client sends an Idempotency-Key header and
/// repeats it when it retries. The action needs a signed in user, returns a value or a status,
/// and must not begin a database transaction of its own.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class IdempotentAttribute : TypeFilterAttribute
{
    public IdempotentAttribute()
        : base(typeof(IdempotencyFilter))
    {
    }
}
