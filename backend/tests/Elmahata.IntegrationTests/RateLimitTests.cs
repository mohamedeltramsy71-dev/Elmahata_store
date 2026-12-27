using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.API.Security;
using Elmahata.IntegrationTests.Support;
using Shouldly;

namespace Elmahata.IntegrationTests;

// None of these requests reaches the database.
[Collection(DatabaseTestGroup.Name)]
public class RateLimitTests : NetworkTest
{
    private const string AppInfo = "/api/v1/app/info";
    private const string General = "RateLimits:GeneralPerMinute";

    public RateLimitTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public void Default_limits_are_those_of_the_plan()
    {
        var settings = new RateLimitSettings();

        settings.LoginPerMinute.ShouldBe(5);
        settings.RefreshPerMinute.ShouldBe(30);
        settings.GeneralPerMinute.ShouldBe(300);
        settings.IdentityPerMinute.ShouldBe(300);
    }

    [Theory]
    [InlineData("/api/v1/auth/login", "RateLimits:LoginPerMinute", HttpStatusCode.BadRequest)]
    [InlineData("/api/v1/auth/refresh", "RateLimits:RefreshPerMinute", HttpStatusCode.Unauthorized)]
    public async Task Endpoint_limit_returns_429(string path, string setting, HttpStatusCode allowed)
    {
        using var factory = CreateFactory((setting, "2"));
        using var client = factory.CreateClient();
        var uri = new Uri(path, UriKind.Relative);

        using var first = await client.PostAsJsonAsync(uri, new { }, Token);
        using var second = await client.PostAsJsonAsync(uri, new { }, Token);
        using var third = await client.PostAsJsonAsync(uri, new { }, Token);
        using var other = await SendAsync(client, HttpMethod.Get, AppInfo);

        first.StatusCode.ShouldBe(allowed);
        second.StatusCode.ShouldBe(allowed);
        third.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        third.Headers.RetryAfter.ShouldNotBeNull();
        var body = await third.Content.ReadFromJsonAsync<JsonElement>(Token);
        body.GetProperty("code").GetString().ShouldBe("too_many_requests");
        other.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Every_address_has_its_own_limit()
    {
        using var factory = CreateFactory((General, "1"));
        using var client = factory.CreateClient();

        using var first = await FromAsync(client, "10.0.0.1");
        using var repeated = await FromAsync(client, "10.0.0.1");
        using var neighbour = await FromAsync(client, "10.0.0.2");

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        repeated.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        neighbour.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Forwarded_address_of_an_unknown_sender_is_ignored()
    {
        using var factory = CreateFactory((General, "1"));
        using var client = factory.CreateClient();

        using var first = await FromAsync(client, "10.0.0.1", forwardedFor: "198.51.100.1");
        using var disguised = await FromAsync(client, "10.0.0.1", forwardedFor: "198.51.100.2");

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        disguised.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Forwarded_address_of_a_known_proxy_is_used()
    {
        using var factory = CreateFactory((General, "1"), ("Proxy:KnownProxies:0", "10.0.0.1"));
        using var client = factory.CreateClient();

        using var first = await FromAsync(client, "10.0.0.1", forwardedFor: "198.51.100.1");
        using var another = await FromAsync(client, "10.0.0.1", forwardedFor: "198.51.100.2");
        using var repeated = await FromAsync(client, "10.0.0.1", forwardedFor: "198.51.100.1");

        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        another.StatusCode.ShouldBe(HttpStatusCode.OK);
        repeated.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Theory]
    [InlineData("RateLimits:GeneralPerMinute")]
    [InlineData("RateLimits:LoginPerMinute")]
    [InlineData("RateLimits:RefreshPerMinute")]
    [InlineData("RateLimits:IdentityPerMinute")]
    public void Invalid_limit_fails_at_startup(string key)
    {
        using var factory = CreateFactory((key, "0"));
        Should.Throw<Microsoft.Extensions.Options.OptionsValidationException>(() => factory.CreateClient());
    }

    [Fact]
    public async Task IPv4_and_mapped_IPv6_share_the_early_budget()
    {
        using var factory = CreateFactory((General, "1"));
        using var client = factory.CreateClient();
        using var first = await FromAsync(client, "10.0.0.1");
        using var mapped = await FromAsync(client, "::ffff:10.0.0.1");
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        mapped.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
    }

    [Fact]
    public async Task Login_and_customer_proofs_share_the_early_security_budget()
    {
        using var factory = CreateFactory(("RateLimits:LoginPerMinute", "1"));
        using var client = factory.CreateClient();
        using var first = await client.PostAsJsonAsync("/api/v1/auth/login", new { }, Token);
        first.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        foreach (var path in new[] { "/api/v1/store/auth/signup-proof", "/api/v1/store/auth/forgot-password",
            "/api/v1/store/orders/00000000-0000-0000-0000-000000000001/request-code",
            "/api/v1/store/orders/00000000-0000-0000-0000-000000000001/verify-code", "/api/v1/store/contact" })
        {
            using var denied = await client.PostAsJsonAsync(path, new { }, Token);
            denied.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        }
    }

    [Fact]
    public async Task Anonymous_requests_are_not_charged_to_an_account_budget()
    {
        using var factory = CreateFactory(("RateLimits:IdentityPerMinute", "1"));
        using var client = factory.CreateClient();
        using var first = await FromAsync(client, "10.0.0.1");
        using var second = await FromAsync(client, "10.0.0.1");
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Early_rejection_is_readable_by_the_allowed_browser_and_not_cacheable()
    {
        using var factory = CreateFactory((General, "1"), ("Cors:AllowedOrigins:0", "https://shop.test"));
        using var client = factory.CreateClient();
        using var first = await SendAsync(client, HttpMethod.Get, AppInfo, ("Origin", "https://shop.test"));
        using var denied = await SendAsync(client, HttpMethod.Get, AppInfo, ("Origin", "https://shop.test"));
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        denied.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
        denied.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ShouldBeGreaterThan(0);
        denied.Headers.CacheControl!.NoStore.ShouldBeTrue();
        denied.Headers.GetValues("Access-Control-Allow-Origin").ShouldHaveSingleItem().ShouldBe("https://shop.test");
        denied.Headers.GetValues("Access-Control-Expose-Headers").ShouldHaveSingleItem().ShouldContain("Retry-After");
    }

    private static Task<HttpResponseMessage> FromAsync(
        HttpClient client,
        string address,
        string? forwardedFor = null)
    {
        var headers = new List<(string Name, string Value)> { (RemoteAddressFilter.Header, address) };

        if (forwardedFor is not null)
        {
            headers.Add(("X-Forwarded-For", forwardedFor));
        }

        return SendAsync(client, HttpMethod.Get, AppInfo, [.. headers]);
    }
}
