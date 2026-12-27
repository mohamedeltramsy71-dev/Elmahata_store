using System.Text;
using Elmahata.Application.Security;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Security;
using Elmahata.UnitTests.Fakes;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Shouldly;

namespace Elmahata.UnitTests.Security;

public class JwtTokenServiceTests
{
    private static readonly DateTime Now = new(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);

    private readonly JwtSettings _settings = new() { SigningKey = NewKey() };

    [Fact]
    public void Token_expires_after_thirty_minutes()
    {
        var token = Create(BranchUser());

        token.ExpiresAtUtc.ShouldBe(Now.AddMinutes(30));
        new JsonWebTokenHandler().ReadJsonWebToken(token.Value).ValidTo.ShouldBe(token.ExpiresAtUtc);
    }

    [Fact]
    public void Token_carries_only_the_agreed_claims()
    {
        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(Create(BranchUser()).Value);

        jwt.GetClaim(TokenClaims.UserId).Value.ShouldBe("7");
        jwt.GetClaim(TokenClaims.SessionId).Value.ShouldBe("123");
        jwt.GetClaim(TokenClaims.UserName).Value.ShouldBe("cashier");
        jwt.GetClaim(TokenClaims.UserType).Value.ShouldBe("DesktopStaff");
        jwt.GetClaim(TokenClaims.BranchId).Value.ShouldBe("3");

        string[] expected =
            ["sub", "sid", "name", "user_type", "branch_id", "iss", "aud", "iat", "nbf", "exp"];
        jwt.Claims.Select(claim => claim.Type).ToArray().ShouldBe(expected, ignoreOrder: true);
    }

    [Fact]
    public void User_without_a_branch_gets_no_branch_claim()
    {
        var user = BranchUser();
        user.BranchId = null;

        var jwt = new JsonWebTokenHandler().ReadJsonWebToken(Create(user).Value);

        jwt.Claims.ShouldNotContain(claim => claim.Type == TokenClaims.BranchId);
    }

    [Fact]
    public async Task Token_is_valid_with_the_signing_key()
    {
        var token = Create(BranchUser());

        var result = await ValidateAsync(token.Value, _settings.SigningKey);

        result.IsValid.ShouldBeTrue();
    }

    [Fact]
    public async Task Token_is_rejected_with_another_key()
    {
        var token = Create(BranchUser());

        var result = await ValidateAsync(token.Value, NewKey());

        result.IsValid.ShouldBeFalse();
    }

    [Fact]
    public void Invalid_session_id_cannot_be_signed()
    {
        var service = new JwtTokenService(Options.Create(_settings), new FakeClock(Now));
        Should.Throw<ArgumentOutOfRangeException>(() => service.CreateAccessToken(BranchUser(), 0));
    }

    private static string NewKey() => Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N");

    private static User BranchUser() => new()
    {
        Id = 7,
        UserName = "cashier",
        UserType = UserType.DesktopStaff,
        BranchId = 3,
    };

    private Elmahata.Application.Abstractions.AccessToken Create(User user) =>
        new JwtTokenService(Options.Create(_settings), new FakeClock(Now)).CreateAccessToken(user, 123);

    private Task<TokenValidationResult> ValidateAsync(string token, string key) =>
        new JsonWebTokenHandler().ValidateTokenAsync(
            token,
            new TokenValidationParameters
            {
                ValidIssuer = _settings.Issuer,
                ValidAudience = _settings.Audience,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)),

                // The fake clock is not the real time.
                ValidateLifetime = false,
            });
}
