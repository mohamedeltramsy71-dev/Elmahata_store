using Elmahata.API.Logging;
using Shouldly;

namespace Elmahata.IntegrationTests;

public class LogSettingsTests
{
    [Fact]
    public void Defaults_keep_thirty_days()
    {
        var settings = new LogSettings();

        settings.IsValid().ShouldBeTrue();
        settings.RetentionDays.ShouldBe(30);
    }

    [Theory]
    [InlineData("", 30, 100)]
    [InlineData("logs", 0, 100)]
    [InlineData("logs", 30, 0)]
    public void Unusable_settings_are_rejected(string folder, int retentionDays, int fileSizeLimitMb)
    {
        var settings = new LogSettings
        {
            Folder = folder,
            RetentionDays = retentionDays,
            FileSizeLimitMb = fileSizeLimitMb,
        };

        settings.IsValid().ShouldBeFalse();
    }
}
