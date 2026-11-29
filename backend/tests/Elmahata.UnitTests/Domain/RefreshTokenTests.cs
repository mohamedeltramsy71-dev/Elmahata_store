using Elmahata.Domain.Identity;
using Shouldly;

namespace Elmahata.UnitTests.Domain;

public class RefreshTokenTests
{
    private static readonly DateTime Now = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Token_is_active_before_it_expires()
    {
        CreateToken().IsActive(Now).ShouldBeTrue();
    }

    [Fact]
    public void Token_is_inactive_once_it_expires()
    {
        var token = CreateToken();

        token.IsActive(token.ExpiresAtUtc).ShouldBeFalse();
    }

    [Fact]
    public void Revoked_token_is_inactive()
    {
        var token = CreateToken();

        token.Revoke(Now);

        token.IsActive(Now).ShouldBeFalse();
    }

    [Fact]
    public void Revoking_again_keeps_the_first_time()
    {
        var token = CreateToken();
        token.Revoke(Now);

        token.Revoke(Now.AddHours(1));

        token.RevokedAtUtc.ShouldBe(Now);
    }

    private static RefreshToken CreateToken() => new() { ExpiresAtUtc = Now.AddDays(1) };
}
