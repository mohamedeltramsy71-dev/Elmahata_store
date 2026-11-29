using Elmahata.Infrastructure.Security;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public class JwtSettingsValidatorTests
{
    private readonly JwtSettingsValidator _validator = new();

    [Fact]
    public void Safe_settings_are_accepted()
    {
        _validator.Validate(null, ValidSettings()).Succeeded.ShouldBeTrue();
    }

    [Theory]
    [InlineData(0, 'k')]
    [InlineData(31, 'k')]
    [InlineData(32, ' ')]
    public void Weak_signing_key_is_rejected(int length, char character)
    {
        var settings = ValidSettings();
        settings.SigningKey = new string(character, length);

        _validator.Validate(null, settings).Failed.ShouldBeTrue();
    }

    [Theory]
    [InlineData("", "audience")]
    [InlineData("issuer", "")]
    public void Missing_issuer_or_audience_is_rejected(string issuer, string audience)
    {
        var settings = ValidSettings();
        settings.Issuer = issuer;
        settings.Audience = audience;

        _validator.Validate(null, settings).Failed.ShouldBeTrue();
    }

    [Fact]
    public void Sessions_last_fourteen_days_by_default()
    {
        new JwtSettings().RefreshTokenDays.ShouldBe(14);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(366)]
    public void Session_length_outside_the_limits_is_rejected(int days)
    {
        var settings = ValidSettings();
        settings.RefreshTokenDays = days;

        _validator.Validate(null, settings).Failed.ShouldBeTrue();
    }

    [Fact]
    public void Failure_message_does_not_show_the_key()
    {
        var settings = ValidSettings();
        settings.SigningKey = new string('k', 31);

        var result = _validator.Validate(null, settings);

        result.FailureMessage.ShouldNotBeNull().ShouldNotContain(settings.SigningKey);
    }

    private static JwtSettings ValidSettings() => new() { SigningKey = new string('k', 32) };
}
