using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace Elmahata.IntegrationTests.Support;

/// <summary>Base class for tests that start the application with their own network settings.</summary>
public abstract class NetworkTest
{
    private readonly ApiFactory _factory;

    protected NetworkTest(ApiFactory factory)
    {
        _factory = factory;
    }

    protected static CancellationToken Token => TestContext.Current.CancellationToken;

    /// <summary>A separate application, so that its request counts start at zero.</summary>
    protected WebApplicationFactory<Program> CreateFactory(params (string Key, string Value)[] settings) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration(configuration => configuration.AddInMemoryCollection(
                settings.ToDictionary(setting => setting.Key, setting => (string?)setting.Value)));
            builder.ConfigureTestServices(
                services => services.AddSingleton<IStartupFilter, RemoteAddressFilter>());
        });

    protected static async Task<HttpResponseMessage> SendAsync(
        HttpClient client,
        HttpMethod method,
        string path,
        params (string Name, string Value)[] headers)
    {
        using var request = new HttpRequestMessage(method, new Uri(path, UriKind.Relative));

        foreach (var (name, value) in headers)
        {
            request.Headers.Add(name, value);
        }

        return await client.SendAsync(request, Token);
    }
}
