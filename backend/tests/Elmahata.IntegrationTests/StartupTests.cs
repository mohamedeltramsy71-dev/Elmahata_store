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
}
