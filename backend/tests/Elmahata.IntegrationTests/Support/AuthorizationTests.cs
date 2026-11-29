using System.Net;
using System.Net.Http.Headers;
using Elmahata.Application.Abstractions;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Security;
using Elmahata.IntegrationTests.Support;
using Microsoft.Extensions.DependencyInjection;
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
        using var client = ClientWith(forger.CreateAccessToken(cashier));

        (await StatusAsync(client, Sell)).ShouldBe(HttpStatusCode.Unauthorized);
    }

    private static async Task<HttpStatusCode> StatusAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(new Uri(path, UriKind.Relative), Token);

        return response.StatusCode;
    }

    private HttpClient ClientFor(User user) =>
        ClientWith(Factory.Services.GetRequiredService<ITokenService>().CreateAccessToken(user));

    private HttpClient ClientWith(AccessToken token)
    {
        var client = Factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Value);

        return client;
    }
}
