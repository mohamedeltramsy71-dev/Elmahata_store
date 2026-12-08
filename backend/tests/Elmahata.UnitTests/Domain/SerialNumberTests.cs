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

    [Theory]
    [InlineData("٤٩٠١٥٤٢٠٣٢٣٧٥١٨", "490154203237518")]
    [InlineData("۴۹۰۱۵۴۲۰۳۲۳۷۵۱۸", "490154203237518")]
    [InlineData("٤٩٠١٥٤٢٠٣٢٣٧٥١٨ ", "490154203237518")]
    [InlineData("٣٥-٢٠٩٩٠٠-١٧٦١٤٨-١", "352099001761481")]
    [InlineData("49015420٣٢٣٧٥١٨", "490154203237518")]
    [InlineData("٤٩ ٠١٥٤٢٠ ٣٢٣٧٥١ ٨", "490154203237518")]
    [InlineData("SN-١٢٣", "SN-123")]
    [InlineData("  SN-۱۲۳  ", "SN-123")]
    [InlineData("٠١٢٣٤٥٦٧٨٩", "0123456789")]
    public void Arabic_digits_are_read_as_the_same_digits_in_latin(string value, string expected)
    {
        SerialNumber.Normalize(value).ShouldBe(expected);
    }

    [Theory]
    [InlineData("٤٩٠١٥٤٢٠٣٢٣٧٥١٨", true)]
    [InlineData("٤٩٠١٥٤٢٠٣٢٣٧٥١٩", false)]
    [InlineData("۳۵۲۰۹۹۰۰۱۷۶۱۴۸۱", true)]
    [InlineData("۳۵۲۰۹۹۰۰۱۷۶۱۴۸۲", false)]
    public void The_luhn_check_runs_after_the_digits_are_converted(string value, bool expected)
    {
        var normalized = SerialNumber.Normalize(value);

        SerialNumber.IsImei(normalized).ShouldBeTrue();
        SerialNumber.IsValid(normalized).ShouldBe(expected);
    }

    [Theory]
    [InlineData("٤٩٠١٥٤٢٠٣٢٣٧٥١٨", "490154203237518")]
    [InlineData("35-209900-176148-1", "٣٥٢٠٩٩٠٠١٧٦١٤٨١")]
    public void One_number_has_one_spelling_whatever_the_digits_it_was_written_with(string left, string right)
    {
        SerialNumber.Normalize(left).ShouldBe(SerialNumber.Normalize(right));
    }

    [Theory]
    [InlineData("490154203237518")]
    [InlineData("٤٩٠١٥٤٢٠٣٢٣٧٥١٨")]
    [InlineData("SN-AB ١٢")]
    [InlineData("12-34")]
    public void Normalizing_twice_changes_nothing(string value)
    {
        var once = SerialNumber.Normalize(value);

        SerialNumber.Normalize(once).ShouldBe(once);
    }

    [Fact]
    public void Letters_and_other_scripts_are_left_alone()
    {
        SerialNumber.Normalize("سيريال-١").ShouldBe("سيريال-1");
        SerialNumber.Normalize("abc").ShouldBe("abc");
    }

    [Fact]
    public void A_missing_value_is_refused()
    {
        Should.Throw<ArgumentNullException>(() => SerialNumber.Normalize(null!));
    }
}
