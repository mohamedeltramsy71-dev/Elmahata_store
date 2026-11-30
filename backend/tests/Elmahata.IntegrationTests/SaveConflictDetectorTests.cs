using Elmahata.Application.Abstractions;
using Elmahata.Domain.Branches;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class SaveConflictDetectorTests : DatabaseTest
{
    public SaveConflictDetectorTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Repeated_unique_value_is_a_duplicate()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        context.Branches.Add(new Branch { Name = "Repeated" });
        await context.SaveChangesAsync(Token);
        context.Branches.Add(new Branch { Name = "Repeated" });

        var exception = await Should.ThrowAsync<DbUpdateException>(() => context.SaveChangesAsync(Token));

        scope.ServiceProvider.GetRequiredService<ISaveConflictDetector>()
            .Detect(exception)
            .ShouldBe(SaveConflict.DuplicateValue);
    }

    [Fact]
    public async Task Changed_row_is_a_concurrency_conflict()
    {
        await using var scope = CreateScope();
        var detector = scope.ServiceProvider.GetRequiredService<ISaveConflictDetector>();

        detector.Detect(new DbUpdateConcurrencyException()).ShouldBe(SaveConflict.Concurrency);
    }

    [Fact]
    public async Task Other_failure_is_not_a_conflict()
    {
        await using var scope = CreateScope();
        var detector = scope.ServiceProvider.GetRequiredService<ISaveConflictDetector>();

        detector.Detect(new DbUpdateException("other")).ShouldBeNull();
    }
}
