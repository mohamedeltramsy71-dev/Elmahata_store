using System.Security.Claims;
using Elmahata.API.Security;
using Elmahata.Application.Security;
using Elmahata.Domain.Identity;
using Microsoft.AspNetCore.Http;
using Shouldly;

namespace Elmahata.IntegrationTests;

public class HttpCurrentUserTests
{
    [Theory]
    [InlineData(UserType.Owner, null, true)]
    [InlineData(UserType.WebStaff, null, true)]
    [InlineData(UserType.DesktopStaff, 3, false)]
    [InlineData(UserType.DesktopStaff, null, false)]
    public void Branch_access_follows_the_token(UserType userType, int? branchId, bool hasAllBranches)
    {
        var claims = new List<Claim>
        {
            new(TokenClaims.UserId, "7"),
            new(TokenClaims.UserType, userType.ToString()),
        };

        if (branchId is not null)
        {
            claims.Add(new Claim(TokenClaims.BranchId, $"{branchId}"));
        }

        var user = CurrentUser(new ClaimsIdentity(claims, "Test"));

        user.IsAuthenticated.ShouldBeTrue();
        user.UserId.ShouldBe(7);
        user.BranchId.ShouldBe(branchId);
        user.HasAllBranchAccess.ShouldBe(hasAllBranches);
    }

    [Fact]
    public void Claims_of_an_unauthenticated_identity_are_ignored()
    {
        var claims = new[]
        {
            new Claim(TokenClaims.UserId, "7"),
            new Claim(TokenClaims.UserType, nameof(UserType.Owner)),
        };

        var user = CurrentUser(new ClaimsIdentity(claims));

        user.IsAuthenticated.ShouldBeFalse();
        user.UserId.ShouldBeNull();
        user.HasAllBranchAccess.ShouldBeFalse();
    }

    [Fact]
    public void Customer_account_is_read_only_from_the_customer_identity()
    {
        var staff = new ClaimsIdentity([new Claim("customer_account_id", "99")], "Staff");
        var customer = new ClaimsIdentity([new Claim("customer_account_id", "7")], CustomerSessionAuthentication.SchemeName);
        var principal = new ClaimsPrincipal(new[] { staff, customer });
        CustomerSessionAuthentication.AccountId(principal).ShouldBe(7);
        Should.Throw<InvalidOperationException>(() => CustomerSessionAuthentication.AccountId(new ClaimsPrincipal(staff)));
    }

    private static HttpCurrentUser CurrentUser(ClaimsIdentity identity)
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };

        return new HttpCurrentUser(new FixedAccessor { HttpContext = context });
    }

    private sealed class FixedAccessor : IHttpContextAccessor
    {
        public HttpContext? HttpContext { get; set; }
    }
}
