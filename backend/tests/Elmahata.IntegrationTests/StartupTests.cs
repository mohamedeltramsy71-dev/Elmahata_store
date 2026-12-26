using Elmahata.IntegrationTests.Support;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class StartupTests : DatabaseTest
{
    public StartupTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public void Application_does_not_start_with_a_short_signing_key()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Jwt:SigningKey"] = "short" })));

        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());

        exception.Message.ShouldContain("Jwt:SigningKey");
    }

    [Fact]
    public void Application_does_not_start_with_a_short_pii_key()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["Security:PiiEncryptionKey"] = "short" })));
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());
        exception.Message.ShouldContain("Security:PiiEncryptionKey");
    }

    [Fact]
    public void Application_rejects_invalid_provider_settings_without_echoing_them()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["WebContactDelivery:Endpoint"] = "http://gateway.example.test/?synthetic-fixture", ["WebContactDelivery:BearerToken"] = "fixture-value" })));
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());
        exception.Message.ShouldContain("WebContactDelivery:Endpoint");
        exception.Message.ShouldNotContain("synthetic-fixture");
        exception.Message.ShouldNotContain("fixture-value");
    }

    [Fact]
    public void Application_rejects_invalid_sql_configuration_before_database_io()
    {
        using var factory = Factory.WithWebHostBuilder(builder =>
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                new Dictionary<string, string?> { ["ConnectionStrings:Default"] = "unsupported-fixture=value" })));
        var exception = Should.Throw<OptionsValidationException>(() => factory.CreateClient());
        exception.Message.ShouldContain("ConnectionStrings:Default");
        exception.Message.ShouldNotContain("unsupported-fixture");
    }
}
