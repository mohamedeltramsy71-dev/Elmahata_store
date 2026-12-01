using System.Globalization;
using Elmahata.Application.Common;
using Shouldly;

namespace Elmahata.UnitTests.Common;

public class CashAmountAttributeTests
{
    [Theory]
    [InlineData("0")]
    [InlineData("0.01")]
    [InlineData("150.50")]
    [InlineData("10.100")]
    [InlineData("1000000000")]
    public void Counted_money_is_accepted(string amount) =>
        new CashAmountAttribute().IsValid(Parse(amount)).ShouldBeTrue();

    [Theory]
    [InlineData("-0.01")]
    [InlineData("0.001")]
    [InlineData("1000000000.01")]
    [InlineData("79228162514264337593543950335")]
    public void Other_amounts_are_refused(string amount) =>
        new CashAmountAttribute().IsValid(Parse(amount)).ShouldBeFalse();

    [Fact]
    public void Missing_amount_is_left_to_the_required_check() =>
        new CashAmountAttribute().IsValid(null).ShouldBeTrue();

    private static decimal Parse(string amount) =>
        decimal.Parse(amount, CultureInfo.InvariantCulture);
}
