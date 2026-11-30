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
    private const string Health = "/health";

    private readonly ApiFactory _factory;

    public HealthTests(ApiFactory factory)
        : base(factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Working_database_is_healthy_for_anyone()
    {
        using var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Remove("X-Client-Version");

        using var response = await SendAsync(client, HttpMethod.Get, Health);

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await response.Content.ReadAsStringAsync(Token))
            .ShouldBe("""{"status":"Healthy","database":"Healthy"}""");
    }

    [Fact]
    public async Task Missing_database_is_unhealthy_without_details()
    {
        using var factory = CreateFactory(("ConnectionStrings:Default", MissingDatabase()));
        using var client = factory.CreateClient();

        using var response = await SendAsync(client, HttpMethod.Get, Health);

        response.StatusCode.ShouldBe(HttpStatusCode.ServiceUnavailable);
        (await response.Content.ReadAsStringAsync(Token))
            .ShouldBe("""{"status":"Unhealthy","database":"Unhealthy"}""");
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
