using Elmahata.Domain.Suppliers;
using Shouldly;
using Xunit;

namespace Elmahata.UnitTests.Domain;

public class EgyptianNationalIdTests
{
    [Theory]
    [InlineData("29505121234567")]
    [InlineData("30112311234567")]
    [InlineData(" 29505121234567 ")]
    public void IsValid_accepts_valid_egyptian_national_ids(string value)
    {
        EgyptianNationalId.IsValid(value).ShouldBeTrue();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    [InlineData("19505121234567")] // invalid century
    [InlineData("49505121234567")] // invalid century
    [InlineData("29513121234567")] // invalid month 13
    [InlineData("29502301234567")] // invalid day Feb 30
    [InlineData("2950512123456a")] // non-digit
    public void IsValid_rejects_invalid_values(string? value)
    {
        EgyptianNationalId.IsValid(value).ShouldBeFalse();
    }

    [Fact]
    public void GetLast4_and_MaskFromLast4_return_expected_values()
    {
        string last4 = EgyptianNationalId.GetLast4("29505121234567");
        last4.ShouldBe("4567");
        EgyptianNationalId.MaskFromLast4(last4).ShouldBe("**********4567");
    }
}
