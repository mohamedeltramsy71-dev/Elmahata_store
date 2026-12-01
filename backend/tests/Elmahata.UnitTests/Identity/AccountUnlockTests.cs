using Elmahata.Domain.Identity;
using Shouldly;

namespace Elmahata.UnitTests.Identity;

public class AccountUnlockTests
{
    private static readonly DateTime Now = new(2026, 3, 10, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Unlock_ends_the_lock_and_starts_a_new_count()
    {
        var user = new User();

        for (var attempt = 0; attempt < LockoutPolicy.MaxFailedAttempts; attempt++)
        {
            user.RegisterFailedLogin(Now);
        }

        user.Unlock();

        user.IsLockedOut(Now).ShouldBeFalse();
        user.FailedLoginCount.ShouldBe(0);
        user.LockoutEndUtc.ShouldBeNull();
    }

    [Fact]
    public void Unlock_does_not_count_as_a_sign_in()
    {
        var user = new User();
        user.RegisterSuccessfulLogin(Now);

        user.Unlock();

        user.LastLoginAtUtc.ShouldBe(Now);
    }
}
