using System.Net;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class HealthTests : NetworkTest
{
    private readonly ApiFactory _factory;

    public HealthTests(ApiFactory factory)
        : base(factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    public async Task Working_database_is_healthy_for_anyone(string path)
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Remove("X-Client-Version");

        using var response = await SendAsync(client, HttpMethod.Get, path);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Token))
            .ShouldBe("""{"status":"Healthy","database":"Healthy"}""");
    }

    [Theory]
    [InlineData("/health")]
    [InlineData("/health/ready")]
    public async Task Missing_database_is_unhealthy_without_details(string path)
    {
        using var factory = CreateFactory(("ConnectionStrings:Default", MissingDatabase()));
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, HttpMethod.Get, path);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(Token))
            .ShouldBe("""{"status":"Unhealthy","database":"Unhealthy"}""");
    }

    [Fact]
    public async Task Health_probes_and_application_requests_have_independent_rate_budgets()
    {
        const string appInfo = "/api/v1/app/info";
        using var factory = CreateFactory(("RateLimits:GeneralPerMinute", "2"));
        using var client = factory.CreateClient();

        await ExpectAsync(appInfo, HttpStatusCode.OK);
        await ExpectAsync(appInfo, HttpStatusCode.OK);
        await ExpectAsync(appInfo, HttpStatusCode.TooManyRequests);
        await ExpectAsync("/health/live", HttpStatusCode.OK);
        await ExpectAsync("/health/ready", HttpStatusCode.OK);
        await ExpectAsync("/health/ready", HttpStatusCode.TooManyRequests);

        async Task ExpectAsync(string path, HttpStatusCode expected)
        {
            using var response = await SendAsync(client, HttpMethod.Get, path);
            response.StatusCode.ShouldBe(expected);
            if (expected == HttpStatusCode.TooManyRequests)
            {
                response.Headers.RetryAfter.ShouldNotBeNull();
            }
        }
    }

    // The same server as the other tests, with a database that was never created.
    private string MissingDatabase()
    {
        using var scope = _factory.Services.CreateScope();
        var configured = scope.ServiceProvider.GetRequiredService<AppDbContext>()
            .Database.GetConnectionString();

        return new SqlConnectionStringBuilder(configured)
        {
            InitialCatalog = $"Elmahata_Missing_{Guid.NewGuid():N}_Test",
        }.ConnectionString;
    }
}
