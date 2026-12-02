using System.Globalization;
using Elmahata.Application.Common;
using Shouldly;

namespace Elmahata.UnitTests.Common;

public class MillimetersAttributeTests
{
    [Theory]
    [InlineData("0.01")]
    [InlineData("32")]
    [InlineData("80.50")]
    [InlineData("1000")]
    public void Real_sizes_are_accepted(string size) =>
        new MillimetersAttribute().IsValid(Parse(size)).ShouldBeTrue();

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("0.001")]
    [InlineData("1000.01")]
    public void Other_sizes_are_refused(string size) =>
        new MillimetersAttribute().IsValid(Parse(size)).ShouldBeFalse();

    [Fact]
    public void Zero_is_accepted_when_allowed()
    {
        var attribute = new MillimetersAttribute { AllowZero = true };

        attribute.IsValid(0m).ShouldBeTrue();
        attribute.IsValid(-0.01m).ShouldBeFalse();
    }

    [Fact]
    public void Missing_size_is_left_to_the_required_check() =>
        new MillimetersAttribute().IsValid(null).ShouldBeTrue();

    private static decimal Parse(string size) => decimal.Parse(size, CultureInfo.InvariantCulture);
}
