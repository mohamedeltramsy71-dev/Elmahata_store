using Elmahata.Domain.Branches;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class DatabaseResetTests : DatabaseTest
{
    public DatabaseResetTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Reset_empties_the_data_and_keeps_the_migration_history()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Branches.Add(new Branch { Name = "A" });
        await context.SaveChangesAsync(cancellationToken);

        await Factory.ResetAsync();

        (await context.Branches.CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Database.GetAppliedMigrationsAsync(cancellationToken)).ShouldNotBeEmpty();
    }
}
