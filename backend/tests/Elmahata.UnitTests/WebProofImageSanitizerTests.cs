using Microsoft.Extensions.Configuration;
using Elmahata.Infrastructure.Exports;
using Shouldly;

namespace Elmahata.UnitTests;

public sealed class WebProofImageSanitizerTests
{
    [Fact]
    public void Renders_a_png_with_fresh_container()
    {
        var input = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAIHRFWHRDb21tZW50AFBSSVZBVEVfRklYVFVSRV9NRVRBREFUQe5VLHsAAABPSURBVHgBAUQAu/8AEECA/xBAgP8QQID/EECA/wAQQID/EECA/xBAgP8QQID/ABBAgP8QQID/EECA/xBAgP8AEECA/xBAgP8QQID/EECA/7/pHPErAqBJAAAAAElFTkSuQmCC");
        var renderer = new WebProofImageSanitizer(new ConfigurationBuilder().Build());
        var clean = renderer.Sanitize(input);

        clean.ShouldNotBeNull();
        clean.AsSpan(0, 8).SequenceEqual(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }).ShouldBeTrue();
        System.Text.Encoding.ASCII.GetString(clean).ShouldNotContain("PRIVATE_FIXTURE_METADATA");
    }
}
