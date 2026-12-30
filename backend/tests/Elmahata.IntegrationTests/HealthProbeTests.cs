using System.Net;
using Elmahata.API.Health;
using Elmahata.Application.Abstractions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed class HealthProbeTests
{
    [Fact]
    public async Task Liveness_skips_database_and_readiness_recovers_when_database_answers()
    {
        var token = TestContext.Current.CancellationToken;
        var database = new SwitchableDatabasePing();
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseTestServer();
        builder.Services.AddSingleton<IDatabasePing>(database);
        builder.Services.AddApiHealth();
        await using var host = builder.Build();
        host.MapApiHealth();
        await host.StartAsync(token);
        using var client = host.GetTestClient();

        await ExpectAsync("/health/live", HttpStatusCode.OK, """{"status":"Healthy"}""");
        database.Pings.ShouldBe(0);

        await ExpectAsync("/health/ready", HttpStatusCode.ServiceUnavailable, """{"status":"Unhealthy","database":"Unhealthy"}""");
        database.Pings.ShouldBe(1);
        await ExpectAsync("/health/live", HttpStatusCode.OK, """{"status":"Healthy"}""");
        database.Pings.ShouldBe(1);

        database.Available = true;
        await ExpectAsync("/health/ready", HttpStatusCode.OK, """{"status":"Healthy","database":"Healthy"}""");
        database.Pings.ShouldBe(2);

        async Task ExpectAsync(string path, HttpStatusCode status, string body)
        {
            using var response = await client.GetAsync(path, token);
            response.StatusCode.ShouldBe(status);
            (await response.Content.ReadAsStringAsync(token)).ShouldBe(body);
            response.Headers.CacheControl.ShouldNotBeNull().NoStore.ShouldBeTrue();
        }
    }

    private sealed class SwitchableDatabasePing : IDatabasePing
    {
        public bool Available { get; set; }
        public int Pings { get; private set; }

        public Task PingAsync(CancellationToken cancellationToken)
        {
            Pings++;
            return Available ? Task.CompletedTask : Task.FromException(new InvalidOperationException("Test database failure detail"));
        }
    }
}
