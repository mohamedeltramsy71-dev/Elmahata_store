using Elmahata.Domain.Catalog;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class SearchNormalizerTests
{
    [Theory]
    [InlineData("أحمد إبراهيم آدم", "احمد ابراهيم ادم")]
    [InlineData("سماعة", "سماعه")]
    [InlineData("مستوى", "مستوي")]
    [InlineData("شَاحِنٌ سَرِيعّ", "شاحن سريع")]
    [InlineData("iPhone 15 PRO", "iphone 15 pro")]
    [InlineData("موديل ١٢٣٤٥٦٧٨٩٠", "موديل 1234567890")]
    [InlineData("جـــراب", "جراب")]
    [InlineData("  جراب \t  شفاف  ", "جراب شفاف")]
    [InlineData("   ", "")]
    public void Spellings_are_unified(string text, string expected)
    {
        SearchNormalizer.Normalize(text).ShouldBe(expected);
    }
}
