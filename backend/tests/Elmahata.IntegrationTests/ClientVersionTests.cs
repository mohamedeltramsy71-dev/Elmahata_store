using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.API.Controllers;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Elmahata.IntegrationTests;

// None of these requests reaches the database.
[Collection(DatabaseTestGroup.Name)]
public class ClientVersionTests
{
    private const string VersionHeader = "X-Client-Version";
    private const string AppInfo = "/api/v1/app/info";

    // Requires a signed in user, so passing the version check shows as 401.
    private const string Protected = "/api/v1/auth/me";

    private readonly ApiFactory _factory;

    public ClientVersionTests(ApiFactory factory)
    {
        _factory = factory;
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task App_info_reports_both_versions()
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, AppInfo, version: null);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(response);
        body.GetProperty("serverVersion").GetString()
            .ShouldBe(typeof(ApiControllerBase).Assembly.GetName().Version?.ToString(3));
        body.GetProperty("minClientVersion").GetString().ShouldBe(ApiFactory.MinClientVersion);
    }

    [Fact]
    public async Task App_info_answers_an_old_client()
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, AppInfo, "0.1.0");

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Theory]
    [InlineData("1.4.9")]
    [InlineData("0.9.0")]
    public async Task Old_client_must_update(string version)
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, Protected, version);

        response.StatusCode.ShouldBe(HttpStatusCode.UpgradeRequired);
        (await BodyAsync(response)).GetProperty("code").GetString().ShouldBe("client_upgrade_required");
    }

    // 1.10.0 is newer than 1.5.0, although it sorts before it as text.
    [Theory]
    [InlineData("1.5.0")]
    [InlineData("1.10.0")]
    [InlineData("2.0.0")]
    public async Task Current_or_newer_client_passes(string version)
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, Protected, version);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Sign_in_is_closed_to_an_old_client()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Remove(VersionHeader);
        client.DefaultRequestHeaders.Add(VersionHeader, "1.0.0");

        using var response = await client.PostAsJsonAsync(
            new Uri("/api/v1/auth/login", UriKind.Relative),
            new { },
            Token);

        response.StatusCode.ShouldBe(HttpStatusCode.UpgradeRequired);
    }

    [Fact]
    public async Task Missing_version_is_rejected()
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, Protected, version: null);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("code").GetString().ShouldBe("client_version_required");
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("2")]
    [InlineData("2.0")]
    [InlineData("2.0.0.0")]
    [InlineData("2.0.0-beta")]
    public async Task Badly_written_version_is_rejected(string version)
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, Protected, version);

        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await BodyAsync(response)).GetProperty("code").GetString().ShouldBe("invalid_client_version");
    }

    [Fact]
    public async Task Website_needs_no_version()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Client-Type", "web");

        using var response = await GetAsync(client, Protected, version: null);

        response.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Unknown_api_path_is_also_checked()
    {
        using var client = _factory.CreateClient();

        using var response = await GetAsync(client, "/API/v1/missing", "1.0.0");

        response.StatusCode.ShouldBe(HttpStatusCode.UpgradeRequired);
    }

    [Fact]
    public void Wrong_minimum_version_stops_the_application()
    {
        using var factory = _factory.WithWebHostBuilder(
            builder => builder.ConfigureAppConfiguration(
                configuration => configuration.AddInMemoryCollection(
                    new Dictionary<string, string?> { ["Api:MinClientVersion"] = "latest" })));

        Should.Throw<OptionsValidationException>(() => factory.CreateClient());
    }

    // Every request states exactly the version it sends, if any.
    private static async Task<HttpResponseMessage> GetAsync(HttpClient client, string path, string? version)
    {
        client.DefaultRequestHeaders.Remove(VersionHeader);

        if (version is not null)
        {
            client.DefaultRequestHeaders.Add(VersionHeader, version);
        }

        return await client.GetAsync(new Uri(path, UriKind.Relative), Token);
    }

    private static Task<JsonElement> BodyAsync(HttpResponseMessage response) =>
        response.Content.ReadFromJsonAsync<JsonElement>(Token);
}
