using Elmahata.Domain.Identity;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class PasswordPolicyTests
{
    private const string UserName = "cashier01";

    [Fact]
    public void Good_password_is_accepted()
    {
        PasswordPolicy.Check("blue-river-42", UserName).ShouldBeEmpty();
    }

    [Theory]
    [InlineData("ab1", PasswordViolation.TooShort)]
    [InlineData("12345678", PasswordViolation.MissingLetter)]
    [InlineData("abcdefgh", PasswordViolation.MissingDigit)]
    public void Broken_rule_is_reported(string password, PasswordViolation expected)
    {
        PasswordPolicy.Check(password, UserName).ShouldHaveSingleItem().ShouldBe(expected);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(128)]
    public void Length_limits_are_accepted(int length)
    {
        var password = "a1" + new string('x', length - 2);

        PasswordPolicy.Check(password, UserName).ShouldBeEmpty();
    }

    [Fact]
    public void Longer_than_the_limit_is_rejected()
    {
        var password = "a1" + new string('x', 127);

        PasswordPolicy.Check(password, UserName).ShouldHaveSingleItem().ShouldBe(PasswordViolation.TooLong);
    }

    [Fact]
    public void Password_equal_to_the_user_name_is_rejected()
    {
        PasswordPolicy.Check("Cashier01", UserName)
            .ShouldHaveSingleItem()
            .ShouldBe(PasswordViolation.MatchesUserName);
    }
}
