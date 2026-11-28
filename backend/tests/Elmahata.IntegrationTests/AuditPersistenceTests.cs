using Elmahata.Application.Abstractions;
using Elmahata.Domain.Branches;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class AuditPersistenceTests : DatabaseTest
{
    public AuditPersistenceTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Saved_data_is_stamped_by_the_application_services()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = 7;
        Factory.CurrentUser.HasAllBranchAccess = true;
        var clock = Factory.Services.GetRequiredService<IClock>();
        var branch = new Branch { Name = "A" };
        var before = clock.UtcNow;

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            context.Branches.Add(branch);
            await context.SaveChangesAsync(cancellationToken);
        }

        var after = clock.UtcNow;

        await using var readScope = CreateScope();
        var saved = await readScope.ServiceProvider
            .GetRequiredService<IAppDbContext>()
            .Branches
            .AsNoTracking()
            .SingleAsync(item => item.Id == branch.Id, cancellationToken);

        saved.CreatedById.ShouldBe(7);
        saved.CreatedAtUtc.ShouldBeInRange(before, after);
        saved.UpdatedAtUtc.ShouldBeNull();
    }
}
