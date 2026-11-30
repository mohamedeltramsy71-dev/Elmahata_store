using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Shouldly;

namespace Elmahata.IntegrationTests;

// None of these requests reaches the database.
[Collection(DatabaseTestGroup.Name)]
public class ApiDocumentationTests : NetworkTest
{
    private const string Document = "/swagger/v1/swagger.json";
    private const string Page = "/swagger/index.html";

    private readonly ApiFactory _factory;

    public ApiDocumentationTests(ApiFactory factory)
        : base(factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Development_describes_the_api_and_its_token()
    {
        using var factory = CreateDevelopmentFactory();
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, HttpMethod.Get, Document);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var document = await response.Content.ReadFromJsonAsync<JsonElement>(Token);
        document.GetProperty("paths").TryGetProperty("/api/v1/auth/login", out _).ShouldBeTrue();
        document.GetProperty("components").GetProperty("securitySchemes")
            .TryGetProperty("bearer", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Development_page_may_run_its_scripts()
    {
        using var factory = CreateDevelopmentFactory();
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, HttpMethod.Get, Page);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.Contains("Content-Security-Policy").ShouldBeFalse();
    }

    [Fact]
    public async Task Development_page_sends_the_client_version()
    {
        using var factory = CreateDevelopmentFactory();
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, HttpMethod.Get, "/swagger/index.js");

        var script = await response.Content.ReadAsStringAsync(Token);
        script.ShouldContain("X-Client-Version");
        script.ShouldContain(ApiFactory.MinClientVersion);
    }

    [Theory]
    [InlineData(Document)]
    [InlineData(Page)]
    public async Task Documentation_is_hidden_outside_development(string path)
    {
        using var client = _factory.CreateClient();

        using var response = await SendAsync(client, HttpMethod.Get, path);

        response.StatusCode.ShouldNotBe(HttpStatusCode.OK);
    }

    private WebApplicationFactory<Program> CreateDevelopmentFactory() =>
        _factory.WithWebHostBuilder(builder => builder.UseEnvironment("Development"));
}
