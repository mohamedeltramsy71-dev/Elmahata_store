namespace Elmahata.IntegrationTests.Support;

/// <summary>Database tests share one application and run one at a time.</summary>
[CollectionDefinition(Name)]
public sealed class DatabaseTestGroup : ICollectionFixture<ApiFactory>
{
    public const string Name = "Database";
}
