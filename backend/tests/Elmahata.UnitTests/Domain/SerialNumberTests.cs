using Elmahata.Domain.Inventory;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class SerialNumberTests
{
    [Theory]
    [InlineData("490154203237518", "490154203237518")]
    [InlineData("35-209900-176148-1", "352099001761481")]
    [InlineData(" 49 015420 323751 8 ", "490154203237518")]
    [InlineData("  SN-AB 12  ", "SN-AB 12")]
    [InlineData("12-34", "12-34")]
    public void Only_an_imei_loses_its_spaces_and_dashes(string value, string expected)
    {
        SerialNumber.Normalize(value).ShouldBe(expected);
    }

    [Theory]
    [InlineData("490154203237518", true)]
    [InlineData("352099001761481", true)]
    [InlineData("490154203237519", false)]
    [InlineData("123456789012345", false)]
    [InlineData("49015420323751", true)]
    [InlineData("C02XK1ABJGH5", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void Imei_must_pass_the_luhn_check(string value, bool expected)
    {
        SerialNumber.IsValid(value).ShouldBe(expected);
    }
}
