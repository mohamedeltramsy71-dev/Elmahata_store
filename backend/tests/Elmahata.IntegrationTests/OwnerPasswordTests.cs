using Elmahata.Infrastructure.Persistence;
using Elmahata.Infrastructure.Persistence.Seeding;
using Elmahata.Infrastructure.Security;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class OwnerPasswordTests : DatabaseTest
{
    public OwnerPasswordTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Weak_owner_password_is_refused_and_nothing_is_saved()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:Owner:FullName"] = "Test Owner",
                ["Seed:Owner:UserName"] = "owner",
                ["Seed:Owner:Password"] = new string('a', 5),
            })
            .Build();
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var seeder = new DatabaseSeeder(
            context,
            new Pbkdf2PasswordHasher(),
            configuration,
            NullLogger<DatabaseSeeder>.Instance);

        await Should.ThrowAsync<InvalidOperationException>(
            () => seeder.SeedAsync(requireOwner: true, cancellationToken));

        (await context.Branches.CountAsync(cancellationToken)).ShouldBe(0);
        (await context.Users.CountAsync(cancellationToken)).ShouldBe(0);
    }
}
