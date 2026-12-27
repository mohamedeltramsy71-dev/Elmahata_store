using Elmahata.Application.WebStore;
using Shouldly;

namespace Elmahata.UnitTests;

public sealed class WebYouTubeTests
{
    [Theory]
    [InlineData("https://www.youtube.com/watch?v=M7lc1UVf-VE")]
    [InlineData("https://youtu.be/M7lc1UVf-VE")]
    [InlineData("https://youtube.com/embed/M7lc1UVf-VE")]
    [InlineData("https://m.youtube.com/shorts/M7lc1UVf-VE")]
    [InlineData("https://youtube.com/watch?feature=share&v=M7lc1UVf-VE#fragment")]
    public void Accepted_links_yield_only_the_identifier(string url) =>
        WebYouTube.VideoId(url).ShouldBe("M7lc1UVf-VE");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("http://youtube.com/watch?v=M7lc1UVf-VE")]
    [InlineData("javascript:alert(1)")]
    [InlineData("data:text/html,test")]
    [InlineData("https://youtube.com.evil.test/watch?v=M7lc1UVf-VE")]
    [InlineData("https://youtube.com@evil.test/watch?v=M7lc1UVf-VE")]
    [InlineData("https://user@youtube.com/watch?v=M7lc1UVf-VE")]
    [InlineData("https://youtube.com:444/watch?v=M7lc1UVf-VE")]
    [InlineData("https://youtube.com/redirect?v=M7lc1UVf-VE")]
    [InlineData("https://youtube.com/watch?v=M7lc1UVf-VE&v=M7lc1UVf-VE")]
    [InlineData("https://youtu.be/M7lc1UVf-V")]
    [InlineData("https://youtube.com/watch?v=M7lc1UVf%2FVE")]
    [InlineData("https://youtu.be/M7lc1UVf.VE")]
    public void Unsafe_or_ambiguous_links_are_rejected(string? url) =>
        WebYouTube.VideoId(url).ShouldBeNull();
}
