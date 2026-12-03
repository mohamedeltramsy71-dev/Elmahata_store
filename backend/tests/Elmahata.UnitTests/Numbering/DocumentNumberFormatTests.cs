using Elmahata.Application.Numbering;
using Shouldly;

namespace Elmahata.UnitTests.Numbering;

public class DocumentNumberFormatTests
{
    [Theory]
    [InlineData("S", 0, 1, "S-000001")]
    [InlineData("SR", 0, 42, "SR-000042")]
    [InlineData("S", 0, 999_999, "S-999999")]
    [InlineData("S", 0, 1_000_000, "S-1000000")]
    [InlineData("S", 2026, 1, "S2026-000001")]
    [InlineData("P", 2026, 123_456, "P2026-123456")]
    public void The_prefix_the_year_and_six_digits_make_the_text(
        string prefix,
        int year,
        int number,
        string expected) =>
        DocumentNumberFormat.Format(prefix, (short)year, number).ShouldBe(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Without_a_prefix_only_the_digits_are_written(string? prefix) =>
        DocumentNumberFormat.Format(prefix, 0, 7).ShouldBe("000007");

    [Fact]
    public void Without_a_prefix_a_year_still_comes_first() =>
        DocumentNumberFormat.Format(null, 2026, 7).ShouldBe("2026-000007");
}
