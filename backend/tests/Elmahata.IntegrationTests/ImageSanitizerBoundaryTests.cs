using Elmahata.Infrastructure.Exports;
using Microsoft.Extensions.Configuration;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed class ImageSanitizerBoundaryTests
{
    [Fact]
    public void Sanitizer_refuses_invalid_input_before_native_rendering()
    {
        var sanitizer = new WebProofImageSanitizer(new ConfigurationBuilder().Build());
        sanitizer.Sanitize([137, 80, 78, 71, 13, 10, 26, 10]).ShouldBeNull();
        sanitizer.Sanitize(new byte[5 * 1024 * 1024 + 1]).ShouldBeNull();
    }
}
