using System.Net;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Elmahata.IntegrationTests;

// None of these requests reaches the database.
[Collection(DatabaseTestGroup.Name)]
public class BrowserSecurityTests : NetworkTest
{
    private const string AppInfo = "/api/v1/app/info";
    private const string Login = "/api/v1/auth/login";
    private const string Website = "https://shop.test";
    private const string Origins = "Cors:AllowedOrigins:0";
    private const string AllowOrigin = "Access-Control-Allow-Origin";

    public BrowserSecurityTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Preflight_of_the_website_is_allowed()
    {
        using var factory = CreateFactory((Origins, Website));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove("X-Client-Version");

        using var response = await PreflightAsync(client, Website);

        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Header(response, AllowOrigin).ShouldBe(Website);
        Header(response, "Access-Control-Allow-Credentials").ShouldBe("true");
    }

    [Fact]
    public async Task Preflight_of_another_website_is_not_allowed()
    {
        using var factory = CreateFactory((Origins, Website));
        using var client = factory.CreateClient();

        using var response = await PreflightAsync(client, "https://other.test");

        response.Headers.Contains(AllowOrigin).ShouldBeFalse();
    }

    [Fact]
    public async Task Website_may_read_the_correlation_id()
    {
        using var factory = CreateFactory((Origins, Website));
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, HttpMethod.Get, AppInfo, ("Origin", Website));

        Header(response, AllowOrigin).ShouldBe(Website);
        Header(response, "Access-Control-Expose-Headers").ShouldContain("X-Correlation-Id");
    }

    [Theory]
    [InlineData("*")]
    [InlineData("shop.test")]
    [InlineData("https://shop.test/")]
    [InlineData("https://shop.test/app")]
    [InlineData("https://user@shop.test")]
    [InlineData("https://*.shop.test")]
    [InlineData("https://shop.test?x=1")]
    [InlineData("https://shop.test#fragment")]
    public void Unusable_origin_stops_the_application(string origin)
    {
        using var factory = CreateFactory((Origins, origin));

        Should.Throw<OptionsValidationException>(() => factory.CreateClient());
    }

    [Theory]
    [InlineData(AppInfo)]
    [InlineData("/test/errors/crash")]
    public async Task Every_response_carries_the_security_headers(string path)
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, HttpMethod.Get, path);

        Header(response, "X-Content-Type-Options").ShouldBe("nosniff");
        Header(response, "X-Frame-Options").ShouldBe("DENY");
        Header(response, "Referrer-Policy").ShouldBe("no-referrer");
        Header(response, "Content-Security-Policy").ShouldContain("default-src 'none'");
    }

    [Fact]
    public async Task Secure_request_asks_the_browser_to_stay_secure()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://api.test") });

        using var response = await SendAsync(client, HttpMethod.Get, AppInfo);

        response.Headers.Contains("Strict-Transport-Security").ShouldBeTrue();
    }

    [Fact]
    public async Task Plain_request_is_redirected_outside_development()
    {
        using var factory = CreateFactory(("https_port", "443"));
        using var client = factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        using var response = await SendAsync(client, HttpMethod.Get, AppInfo);

        response.StatusCode.ShouldBe(HttpStatusCode.TemporaryRedirect);
        response.Headers.Location!.Scheme.ShouldBe("https");
    }

    [Theory]
    [InlineData("/api/v1/auth/refresh", "https://other.test")]
    [InlineData("/api/v1/store/auth/logout", "https://other.test")]
    [InlineData("/api/v1/store/cart/merge", "null")]
    [InlineData("/api/v1/store/orders", "https://shop.test.evil.test")]
    public async Task Untrusted_browser_write_is_rejected_before_the_action(string path, string origin)
    {
        using var factory = CreateFactory((Origins, Website));
        using var client = factory.CreateClient();
        using var response = await SendAsync(client, HttpMethod.Post, path,
            ("Origin", origin), ("X-Client-Type", "web"));
        response.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await response.Content.ReadAsStringAsync(Token)).ShouldContain("browser_origin_forbidden");
        response.Headers.Contains("Set-Cookie").ShouldBeFalse();
    }

    [Fact]
    public async Task Fetch_metadata_and_allowed_origin_preserve_the_browser_contract()
    {
        using var factory = CreateFactory((Origins, Website));
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://api.test")
        });
        const string logout = "/api/v1/store/auth/logout";
        using var missingOrigin = await SendAsync(client, HttpMethod.Post, logout,
            ("Sec-Fetch-Site", "same-site"), ("X-Client-Type", "web"));
        missingOrigin.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var trusted = await SendAsync(client, HttpMethod.Post, logout,
            ("Origin", Website), ("Sec-Fetch-Site", "same-site"), ("X-Client-Type", "web"));
        trusted.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var same = await SendAsync(client, HttpMethod.Post, logout,
            ("Origin", "https://api.test"), ("Sec-Fetch-Site", "same-origin"), ("X-Client-Type", "web"));
        same.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var native = await SendAsync(client, HttpMethod.Post, logout, ("X-Client-Type", "web"));
        native.StatusCode.ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Preflight_exposes_only_the_documented_browser_contract()
    {
        using var factory = CreateFactory((Origins, Website));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Remove("X-Client-Version");
        using var response = await SendAsync(client, HttpMethod.Options, Login,
            ("Origin", Website), ("Access-Control-Request-Method", "POST"),
            ("Access-Control-Request-Headers", "authorization,content-type,idempotency-key,x-client-type,x-client-version,x-correlation-id,x-order-grant"));
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Header(response, AllowOrigin).ShouldBe(Website);
        Header(response, "Access-Control-Allow-Credentials").ShouldBe("true");
        var methods = string.Join(",", response.Headers.GetValues("Access-Control-Allow-Methods")).Split(',').Select(value => value.Trim()).ToArray();
        methods.OrderBy(value => value).ShouldBe(new[] { "DELETE", "GET", "HEAD", "POST", "PUT" });
        var headers = string.Join(",", response.Headers.GetValues("Access-Control-Allow-Headers")).Split(',').Select(value => value.Trim().ToLowerInvariant()).ToArray();
        headers.OrderBy(value => value).ShouldBe(new[] { "accept", "authorization", "content-type", "idempotency-key", "x-client-type", "x-client-version", "x-correlation-id", "x-order-grant" });
    }

    [Fact]
    public async Task Order_grant_header_is_allowed_for_tracking_preflight()
    {
        using var factory = CreateFactory((Origins, Website));
        using var client = factory.CreateClient();
        using var response = await SendAsync(client, HttpMethod.Options,
            "/api/v1/store/orders/00000000-0000-0000-0000-000000000001/tracking",
            ("Origin", Website), ("Access-Control-Request-Method", "GET"),
            ("Access-Control-Request-Headers", "x-order-grant"));
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        Header(response, AllowOrigin).ShouldBe(Website);
        string.Join(",", response.Headers.GetValues("Access-Control-Allow-Headers")).ToLowerInvariant()
            .ShouldContain("x-order-grant");
    }

    [Fact]
    public async Task Preflight_does_not_grant_unlisted_methods_or_headers()
    {
        using var factory = CreateFactory((Origins, Website));
        using var client = factory.CreateClient();
        using var response = await SendAsync(client, HttpMethod.Options, Login,
            ("Origin", Website), ("Access-Control-Request-Method", "TRACE"),
            ("Access-Control-Request-Headers", "x-unlisted"));
        response.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        string.Join(",", response.Headers.GetValues("Access-Control-Allow-Methods")).ShouldNotContain("TRACE");
        string.Join(",", response.Headers.GetValues("Access-Control-Allow-Headers")).ShouldNotContain("x-unlisted");
    }

    [Fact]
    public async Task Empty_origin_list_does_not_grant_cross_origin_credentials()
    {
        using var factory = CreateFactory();
        using var client = factory.CreateClient();
        using var response = await PreflightAsync(client, Website);
        response.Headers.Contains(AllowOrigin).ShouldBeFalse();
        response.Headers.Contains("Access-Control-Allow-Credentials").ShouldBeFalse();
    }

    [Theory]
    [InlineData("not-an-ip")]
    [InlineData("0.0.0.0")]
    [InlineData("::")]
    public void Invalid_proxy_address_stops_the_application(string address)
    {
        using var factory = CreateFactory(("Proxy:KnownProxies:0", address));
        Should.Throw<OptionsValidationException>(() => factory.CreateClient());
    }

    private static Task<HttpResponseMessage> PreflightAsync(HttpClient client, string origin) =>
        SendAsync(
            client,
            HttpMethod.Options,
            Login,
            ("Origin", origin),
            ("Access-Control-Request-Method", "POST"),
            ("Access-Control-Request-Headers", "content-type"));

    private static string Header(HttpResponseMessage response, string name) =>
        response.Headers.GetValues(name).ShouldHaveSingleItem();
}
