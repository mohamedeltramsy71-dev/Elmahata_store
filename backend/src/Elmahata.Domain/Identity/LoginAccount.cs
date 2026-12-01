using Elmahata.Domain.Common;

namespace Elmahata.Domain.Identity;

/// <summary>Sign in state shared by staff users and website customer accounts.</summary>
public abstract class LoginAccount : AuditableEntity
{
    /// <summary>Null for accounts that only sign in with Google.</summary>
    public string? PasswordHash { get; set; }

    public string? GoogleSubject { get; set; }

    public bool IsActive { get; set; } = true;

    public int FailedLoginCount { get; private set; }

    public DateTime? LockoutEndUtc { get; private set; }

    public DateTime? LastLoginAtUtc { get; private set; }

    public bool IsLockedOut(DateTime nowUtc) => LockoutEndUtc > nowUtc;

    /// <summary>Counts a failed attempt. Attempts made while locked do not extend the lock.</summary>
    public void RegisterFailedLogin(DateTime nowUtc)
    {
        if (IsLockedOut(nowUtc))
        {
            return;
        }

        // A lock that has ended starts a new count.
        if (LockoutEndUtc is not null)
        {
            Unlock();
        }

        FailedLoginCount++;

        if (FailedLoginCount >= LockoutPolicy.MaxFailedAttempts)
        {
            LockoutEndUtc = nowUtc + LockoutPolicy.Duration;
        }
    }

    public void RegisterSuccessfulLogin(DateTime nowUtc)
    {
        Unlock();
        LastLoginAtUtc = nowUtc;
    }

    /// <summary>Ends a lock and forgets the failed attempts.</summary>
    public void Unlock()
    {
        FailedLoginCount = 0;
        LockoutEndUtc = null;
    }
}
