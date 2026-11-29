using Microsoft.Extensions.DependencyInjection;

namespace Elmahata.IntegrationTests.Support;

/// <summary>Base class: every test starts with an empty database.</summary>
public abstract class DatabaseTest : IAsyncLifetime
{
    protected DatabaseTest(ApiFactory factory)
    {
        Factory = factory;
    }

    protected ApiFactory Factory { get; }

    public async ValueTask InitializeAsync() => await Factory.ResetAsync();

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    protected AsyncServiceScope CreateScope() => Factory.Services.CreateAsyncScope();
}
