using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class LoginLockoutTests
{
    private static readonly DateTime Now = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Account_stays_open_before_the_fifth_failure()
    {
        var user = new User();

        Fail(user, 4);

        user.FailedLoginCount.ShouldBe(4);
        user.IsLockedOut(Now).ShouldBeFalse();
    }

    [Fact]
    public void Fifth_failure_locks_the_account_for_fifteen_minutes()
    {
        var user = new User();

        Fail(user, 5);

        user.LockoutEndUtc.ShouldBe(Now.AddMinutes(15));
        user.IsLockedOut(Now).ShouldBeTrue();
    }

    [Fact]
    public void Failures_while_locked_do_not_extend_the_lock()
    {
        var user = new User();
        Fail(user, 5);

        user.RegisterFailedLogin(Now.AddMinutes(10));

        user.LockoutEndUtc.ShouldBe(Now.AddMinutes(15));
        user.FailedLoginCount.ShouldBe(5);
    }

    [Fact]
    public void Lock_ends_after_its_duration()
    {
        var user = new User();
        Fail(user, 5);

        user.IsLockedOut(Now.AddMinutes(15)).ShouldBeFalse();
    }

    [Fact]
    public void Failure_after_an_ended_lock_starts_a_new_count()
    {
        var user = new User();
        Fail(user, 5);

        user.RegisterFailedLogin(Now.AddMinutes(16));

        user.FailedLoginCount.ShouldBe(1);
        user.LockoutEndUtc.ShouldBeNull();
    }

    [Fact]
    public void Successful_login_resets_the_count_and_records_the_time()
    {
        var user = new User();
        Fail(user, 3);

        user.RegisterSuccessfulLogin(Now);

        user.FailedLoginCount.ShouldBe(0);
        user.LockoutEndUtc.ShouldBeNull();
        user.LastLoginAtUtc.ShouldBe(Now);
    }

    [Fact]
    public void Customer_accounts_follow_the_same_policy()
    {
        var account = new CustomerAccount();

        Fail(account, 5);

        account.IsLockedOut(Now).ShouldBeTrue();
    }

    private static void Fail(LoginAccount account, int times)
    {
        for (var attempt = 0; attempt < times; attempt++)
        {
            account.RegisterFailedLogin(Now);
        }
    }
}
