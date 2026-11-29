using Elmahata.Infrastructure.Security;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public class RefreshTokenGeneratorTests
{
    private readonly RefreshTokenGenerator _generator = new();

    [Fact]
    public void Every_token_is_new_and_safe_to_send_in_a_url()
    {
        var first = _generator.Create();
        var second = _generator.Create();

        first.ShouldNotBe(second);
        first.Length.ShouldBe(43);
        first.ShouldAllBe(character => char.IsAsciiLetterOrDigit(character) || character == '-' || character == '_');
    }

    [Fact]
    public void Hash_is_stable_and_is_not_the_token()
    {
        var token = _generator.Create();

        var hash = _generator.Hash(token);

        hash.ShouldBe(_generator.Hash(token));
        hash.ShouldNotBe(token);
        hash.Length.ShouldBe(64);
    }
}
