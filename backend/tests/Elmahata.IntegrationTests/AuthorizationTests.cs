using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Elmahata.Application.Security;
using Elmahata.Application.WebStore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Security;
using Elmahata.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Configuration;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class AuthorizationTests : AccessTest
{
    private const string Public = "/test/public";
    private const string Unmarked = "/test/unmarked";
    private const string BeforePasswordChange = "/test/before-password-change";
    private const string Sell = "/test/sell";
    private const string ManageUsers = "/test/manage-users";

    public AuthorizationTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Staff_identity_budget_is_shared_across_sessions_and_addresses_but_not_accounts()
    {
        await SeedAsync();
        var first = await AddStaffAsync(UserType.DesktopStaff);
        var second = await AddStaffAsync(UserType.DesktopStaff);
        var firstToken = StaffTestSession.Issue(Factory.Services, first).Value;
        var nextToken = StaffTestSession.Issue(Factory.Services, first).Value;
        var otherToken = StaffTestSession.Issue(Factory.Services, second).Value;
        using var host = Factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
                new Dictionary<string, string?> { ["RateLimits:IdentityPerMinute"] = "1" }));
            builder.ConfigureTestServices(services => services.AddSingleton<Microsoft.AspNetCore.Hosting.IStartupFilter, RemoteAddressFilter>());
        });
        using var client = host.CreateClient();
        async Task<HttpResponseMessage> Call(string token, string address)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, Unmarked);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            request.Headers.Add(RemoteAddressFilter.Header, address);
            return await client.SendAsync(request, Token);
        }
        using var allowed = await Call(firstToken, "10.0.0.1");
        using var blocked = await Call(nextToken, "10.0.0.2");
        using var other = await Call(otherToken, "10.0.0.1");
        allowed.StatusCode.ShouldBe(HttpStatusCode.OK);
        blocked.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        blocked.Headers.RetryAfter.ShouldNotBeNull();
        blocked.Headers.CacheControl!.NoStore.ShouldBeTrue();
        (await blocked.Content.ReadAsStringAsync(Token)).ShouldContain("too_many_requests");
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Anonymous_request_reaches_only_public_endpoints()
    {
        using var client = Factory.CreateClient();

        (await StatusAsync(client, Public)).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(client, Unmarked)).ShouldBe(HttpStatusCode.Unauthorized);
        (await StatusAsync(client, BeforePasswordChange)).ShouldBe(HttpStatusCode.Unauthorized);
        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Permission_decides_which_endpoint_is_open()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = ClientFor(cashier);

        (await StatusAsync(client, Unmarked)).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(client, ManageUsers)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Owner_reaches_owner_only_endpoints()
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        using var client = ClientFor(owner);

        (await StatusAsync(client, ManageUsers)).ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Withdrawn_permission_applies_to_the_same_token()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = ClientFor(cashier);
        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.OK);

        await RemoveFromCashierRoleAsync("Sales.Create");

        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Temporary_password_opens_only_marked_endpoints()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(
            UserType.DesktopStaff,
            isCashier: true,
            mustChangePassword: true);
        using var client = ClientFor(cashier);

        (await StatusAsync(client, BeforePasswordChange)).ShouldBe(HttpStatusCode.OK);
        (await StatusAsync(client, Unmarked)).ShouldBe(HttpStatusCode.Forbidden);
        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Disabled_user_is_refused_with_the_same_token()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = ClientFor(cashier);
        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.OK);

        await DisableAsync(cashier.Id);

        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Unauthorized);
        (await StatusAsync(client, BeforePasswordChange)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Expired_token_is_refused()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = ClientFor(cashier);

        Factory.Clock.Advance(TimeSpan.FromMinutes(31));

        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Token_signed_with_another_key_is_refused()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        var otherKey = new JwtSettings { SigningKey = Guid.NewGuid().ToString("N") + Guid.NewGuid().ToString("N") };
        var forger = new JwtTokenService(Options.Create(otherKey), Factory.Clock);
        using var client = ClientWith(forger.CreateAccessToken(cashier, StaffTestSession.Create(Factory.Services, cashier)));

        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Staff_jwt_rejects_wrong_issuer_audience_type_algorithm_signature_and_lifetime()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        var settings = Factory.Services.GetRequiredService<IOptions<JwtSettings>>().Value;
        var now = Factory.Clock.UtcNow;
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey));
        var handler = new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false };
        var sessionId = StaffTestSession.Create(Factory.Services, cashier);
        var otherStaff = await AddStaffAsync(UserType.DesktopStaff);
        var otherSessionId = StaffTestSession.Create(Factory.Services, otherStaff);
        SecurityTokenDescriptor CreateDescriptor() => new()
        {
            TokenType = "JWT",
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(30),
            SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [TokenClaims.UserId] = cashier.Id.ToString(System.Globalization.CultureInfo.InvariantCulture),
                [TokenClaims.SessionId] = sessionId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                [TokenClaims.UserName] = cashier.UserName,
                [TokenClaims.UserType] = nameof(UserType.DesktopStaff),
            },
        };

        using var client = ClientWith(new AccessToken(handler.CreateToken(CreateDescriptor()), now.AddMinutes(30)));
        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.OK);
        Action<SecurityTokenDescriptor>[] invalid =
        [
            token => token.Issuer = "wrong-issuer",
            token => token.Audience = "wrong-audience",
            token => token.Audience = settings.Audience + "/",
            token => token.TokenType = "other",
            token => token.SigningCredentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha384),
            token => token.SigningCredentials = null,
            token => token.Expires = null,
            token => token.NotBefore = null,
            token => { token.NotBefore = now.AddMinutes(1); token.Expires = now.AddMinutes(31); },
            token => token.Expires = now.AddMinutes(60),
            token => token.Claims.Remove(TokenClaims.UserName),
            token => token.Claims.Remove(TokenClaims.SessionId),
            token => token.Claims[TokenClaims.SessionId] = 0,
            token => token.Claims[TokenClaims.SessionId] = long.MaxValue,
            token => token.Claims[TokenClaims.SessionId] = otherSessionId,
            token => token.Claims[TokenClaims.UserType] = "unknown",
            token => token.Claims[TokenClaims.UserType] = nameof(UserType.Owner),
            token => token.Claims[TokenClaims.UserType] = nameof(UserType.WebStaff),
            token => token.Claims[TokenClaims.BranchId] = -1,
            token => token.Claims[TokenClaims.BranchId] = 123,
        ];
        foreach (var modify in invalid)
        {
            var descriptor = CreateDescriptor();
            modify(descriptor);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", handler.CreateToken(descriptor));
            using var response = await client.GetAsync(Sell, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
            string.Join(" ", response.Headers.WwwAuthenticate).ShouldNotContain("error_description");
        }
    }

    [Fact]
    public async Task Staff_jwt_expires_at_the_exact_boundary()
    {
        await SeedAsync();
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var client = ClientFor(cashier);
        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.OK);
        Factory.Clock.Advance(TimeSpan.FromMinutes(30));
        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Guest_secrets_and_oversized_bearer_tokens_cannot_open_staff_or_customer_routes()
    {
        using var client = Factory.CreateClient();
        var guest = Factory.Services.GetRequiredService<IWebGuestTokenGenerator>().Create();
        foreach (var value in new[] { guest, new string('a', 5000) })
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", value);
            (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Unauthorized);
            (await StatusAsync(client, "/api/v1/store/me/addresses")).ShouldBe(HttpStatusCode.Unauthorized);
        }
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Token);

        return response.StatusCode;
    }

    private HttpClient ClientFor(User user) =>
        ClientWith(StaffTestSession.Issue(Factory.Services, user));

    private HttpClient ClientWith(AccessToken token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }
}
