using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ProductionTransportTests(ApiFactory factory) : DatabaseTest(factory)
{
    private const string AppInfo = "/api/v1/app/info";
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Production_https_responses_preserve_security_headers_including_denials_and_exceptions()
    {
        await WithProductionAsync(async host =>
        {
            using var client = host.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://api.test"), AllowAutoRedirect = false,
            });
            foreach (var (path, status) in new[]
            {
                (AppInfo, HttpStatusCode.OK), ("/test/unmarked", HttpStatusCode.Unauthorized),
                ("/test/errors/forbidden", HttpStatusCode.Forbidden), ("/test/errors/missing", HttpStatusCode.NotFound),
                ("/test/errors/crash", HttpStatusCode.InternalServerError),
            })
            {
                using var response = await client.GetAsync(path, Token);
                response.StatusCode.ShouldBe(status);
                AssertHeaders(response, secure: true);
                if (status == HttpStatusCode.InternalServerError)
                    (await response.Content.ReadAsStringAsync(Token)).ShouldNotContain(ErrorProbeController.InternalDetail);
            }

            foreach (var path in new[] { "/swagger/v1/swagger.json", "/swagger/index.html" })
            {
                using var response = await client.GetAsync(path, Token);
                response.StatusCode.ShouldNotBe(HttpStatusCode.OK);
                AssertHeaders(response, secure: true);
            }
        });
    }

    [Fact]
    public async Task Production_http_redirects_when_https_port_is_configured()
    {
        await WithProductionAsync(async host =>
        {
            using var client = host.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("http://api.test"), AllowAutoRedirect = false,
            });
            using var response = await client.GetAsync(AppInfo, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.TemporaryRedirect);
            response.Headers.Location!.Scheme.ShouldBe("https");
            AssertHeaders(response, secure: false);
        }, httpsPort: 443);
    }

    [Fact]
    public async Task Production_http_without_a_discoverable_https_port_cannot_reach_the_api()
    {
        await WithProductionAsync(async host =>
        {
            using var client = host.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("http://api.test"), AllowAutoRedirect = false,
            });
            using var response = await client.GetAsync(AppInfo, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
            (await response.Content.ReadAsStringAsync(Token)).ShouldContain("https_required");
            AssertHeaders(response, secure: false);
        });
    }

    [Fact]
    public async Task Production_https_rate_limit_response_preserves_security_headers()
    {
        await WithProductionAsync(async host =>
        {
            using var client = host.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://api.test") });
            using var first = await client.GetAsync(AppInfo, Token);
            first.StatusCode.ShouldBe(HttpStatusCode.OK);
            using var rejected = await client.GetAsync(AppInfo, Token);
            rejected.StatusCode.ShouldBe(HttpStatusCode.TooManyRequests);
            AssertHeaders(rejected, secure: true);
            rejected.Headers.Contains("Retry-After").ShouldBeTrue();
        }, generalLimit: 1);
    }

    [Theory]
    [InlineData(null, "10.0.0.1", false)]
    [InlineData("10.0.0.1", "10.0.0.2", false)]
    [InlineData("10.0.0.1", "10.0.0.1", true)]
    public async Task Production_accepts_forwarded_https_only_from_the_configured_proxy(string? knownProxy, string remote, bool trusted)
    {
        await WithProductionAsync(async host =>
        {
            using var client = host.CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("http://api.test"), AllowAutoRedirect = false,
            });
            using var request = new HttpRequestMessage(HttpMethod.Get, AppInfo);
            request.Headers.Add(RemoteAddressFilter.Header, remote);
            request.Headers.Add("X-Forwarded-For", "198.51.100.1");
            request.Headers.Add("X-Forwarded-Proto", "https");
            using var response = await client.SendAsync(request, Token);
            response.StatusCode.ShouldBe(trusted ? HttpStatusCode.OK : HttpStatusCode.BadRequest);
            AssertHeaders(response, secure: trusted);
        }, knownProxy: knownProxy);
    }

    [Fact]
    public async Task Production_rejects_http_browser_origins()
    {
        await WithProductionAsync(host =>
        {
            Should.Throw<Microsoft.Extensions.Options.OptionsValidationException>(() => host.CreateClient());
            return Task.CompletedTask;
        }, origin: "http://shop.test");
    }

    [Fact]
    public async Task Deployed_context_rejects_insecure_sql_after_configuration_changes()
    {
        await WithProductionAsync(host =>
        {
            using var client = host.CreateClient();
            var configuration = host.Services.GetRequiredService<IConfiguration>();
            configuration["ConnectionStrings:Default"] = ApiFactory.TransportOnlyConnectionString + ";TrustServerCertificate=True";
            using var scope = host.Services.CreateScope();
            var error = Should.Throw<InvalidOperationException>(() => scope.ServiceProvider.GetRequiredService<Elmahata.Infrastructure.Persistence.AppDbContext>());
            error.Message.ShouldContain("TrustServerCertificate=False");
            return Task.CompletedTask;
        });
    }

    private static void AssertHeaders(HttpResponseMessage response, bool secure)
    {
        response.Headers.GetValues("X-Content-Type-Options").ShouldHaveSingleItem().ShouldBe("nosniff");
        response.Headers.GetValues("X-Frame-Options").ShouldHaveSingleItem().ShouldBe("DENY");
        response.Headers.GetValues("Referrer-Policy").ShouldHaveSingleItem().ShouldBe("no-referrer");
        response.Headers.GetValues("Content-Security-Policy").ShouldHaveSingleItem()
            .ShouldBe("default-src 'none'; frame-ancestors 'none'");
        response.Headers.Contains("Strict-Transport-Security").ShouldBe(secure);
        if (secure) response.Headers.GetValues("Strict-Transport-Security").ShouldHaveSingleItem().ShouldContain("max-age=");
    }

    // Actual Production environment, using an isolated synthetic certificate and key ring.
    private async Task WithProductionAsync(Func<WebApplicationFactory<Program>, Task> run, int? httpsPort = null, int generalLimit = 100000,
        string? knownProxy = null, string? origin = null)
    {
        var folder = Directory.CreateTempSubdirectory("elmahata-e1-");
        try
        {
            var ring = folder.CreateSubdirectory("keys");
            var password = Guid.NewGuid().ToString("N");
            var certificatePath = Path.Combine(folder.FullName, "fixture.pfx");
            using var rsa = RSA.Create(2048);
            var request = new CertificateRequest("CN=Elmahata E1 test fixture", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var cert = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
            File.WriteAllBytes(certificatePath, cert.Export(X509ContentType.Pfx, password));
            using var host = Factory.WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Production");
                builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["ConnectionStrings:Default"] = ApiFactory.TransportOnlyConnectionString,
                    ["DataProtection:KeyDirectory"] = ring.FullName,
                    ["DataProtection:ApplicationName"] = "elmahata-e1-transport-fixture",
                    ["DataProtection:CertificatePath"] = certificatePath,
                    ["DataProtection:CertificatePassword"] = password,
                    ["HTTPS_PORT"] = "", ["ANCM_HTTPS_PORT"] = "",
                    ["RateLimits:GeneralPerMinute"] = generalLimit.ToString(System.Globalization.CultureInfo.InvariantCulture),
                }));
                if (knownProxy is not null)
                    builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
                        new Dictionary<string, string?> { ["Proxy:KnownProxies:0"] = knownProxy }));
                if (origin is not null)
                    builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
                        new Dictionary<string, string?> { ["Cors:AllowedOrigins:0"] = origin }));
                builder.ConfigureTestServices(services =>
                {
                    services.AddSingleton<IStartupFilter, RemoteAddressFilter>();
                    services.PostConfigure<HttpsRedirectionOptions>(options => options.HttpsPort = httpsPort);
                    // No production worker should touch the isolated DB in this transport-only host.
                    foreach (var descriptor in services.Where(item => item.ServiceType == typeof(IHostedService) &&
                        item.ImplementationType?.FullName == "Elmahata.API.Services.WebOrderExpiryWorker").ToArray())
                        services.Remove(descriptor);
                });
            });
            await run(host);
        }
        finally { folder.Delete(recursive: true); }
    }
}
