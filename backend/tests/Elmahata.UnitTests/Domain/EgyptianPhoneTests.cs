using Elmahata.Domain.Customers;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public sealed class EgyptianPhoneTests
{
    [Theory]
    [InlineData("01012345678", "+201012345678")]
    [InlineData("+20 (10) 1234-5678", "+201012345678")]
    [InlineData("٠٠٢٠ ١٠١٢٣٤٥٦٧٨", "+201012345678")]
    [InlineData("۰۱۰۱۲۳۴۵۶۷۸", "+201012345678")]
    [InlineData("02 1234 5678", "+20212345678")]
    public void Common_formats_have_one_canonical_value(string input, string expected)
    {
        EgyptianPhone.TryNormalize(input, out var normalized).ShouldBeTrue();
        normalized.ShouldBe(expected);
    }

    [Theory]
    [InlineData("01612345678")]
    [InlineData("+44 1012345678")]
    [InlineData("01012345678 ext 9")]
    [InlineData("0101234567+8")]
    public void Invalid_formats_do_not_produce_a_customer_key(string input)
    {
        EgyptianPhone.TryNormalize(input, out var normalized).ShouldBeFalse();
        normalized.ShouldBeEmpty();
    }
}
