namespace Elmahata.Domain.Identity;

/// <summary>When an account is locked after failed sign in attempts.</summary>
public static class LockoutPolicy
{
    public const int MaxFailedAttempts = 5;

    public static readonly TimeSpan Duration = TimeSpan.FromMinutes(15);
}
