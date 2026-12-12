using Elmahata.Domain.Branches;
using Elmahata.Domain.Numbering;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class CustomersAndSalesUpgradeTests : DatabaseTest
{
    public CustomersAndSalesUpgradeTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Existing_website_account_keeps_its_identity_and_existing_branches_get_a_sequence()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var fixture = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var connection = new SqlConnectionStringBuilder(fixture.Database.GetConnectionString())
        {
            InitialCatalog = $"Elmahata_PhaseB_{Guid.NewGuid():N}_Test",
        };
        TestDatabaseGuard.EnsureTestDatabase(connection.ConnectionString);

        var options = new DbContextOptionsBuilder<AppDbContext>()
            .UseSqlServer(connection.ConnectionString)
            .Options;
        await using var context = new AppDbContext(options, new TestCurrentUser { HasAllBranchAccess = true });

        try
        {
            var previous = context.Database.GetMigrations().Single(name =>
                name.EndsWith("_AddSuppliersAndPurchasing", StringComparison.Ordinal));
            await context.GetService<IMigrator>().MigrateAsync(previous, token);

            var branch = new Branch { Name = "Existing branch", CreatedAtUtc = Factory.Clock.UtcNow };
            context.Branches.Add(branch);
            await context.SaveChangesAsync(token);

            await context.Database.ExecuteSqlRawAsync(
                """
                INSERT INTO [dbo].[CustomerAccounts]
                    ([CustomerId], [Email], [IsDeleted], [CreatedAtUtc], [IsActive], [FailedLoginCount])
                VALUES (42, N'legacy@example.test', 0, '2026-12-01', 1, 0);
                """, token);

            var blocked = await Should.ThrowAsync<SqlException>(() => context.Database.MigrateAsync(token));
            blocked.Number.ShouldBe(51041);
            (await context.Database.GetAppliedMigrationsAsync(token)).Last().ShouldBe(previous);

            await context.Database.ExecuteSqlRawAsync(
                """
                CREATE TABLE [dbo].[Group4LegacyCustomerLinks] (
                    [CustomerId] int NOT NULL PRIMARY KEY,
                    [FullName] nvarchar(200) NOT NULL,
                    [SearchName] nvarchar(200) NOT NULL,
                    [Phone] nvarchar(30) NOT NULL,
                    [NormalizedPhone] nvarchar(20) NOT NULL UNIQUE,
                    [IsActive] bit NOT NULL DEFAULT (1)
                );
                INSERT INTO [dbo].[Group4LegacyCustomerLinks]
                    ([CustomerId], [FullName], [SearchName], [Phone], [NormalizedPhone])
                VALUES (42, N'Legacy Customer', N'legacy customer', N'01012345678', N'+201012345678');
                """, token);

            await context.Database.MigrateAsync(token);

            var account = await context.CustomerAccounts.AsNoTracking().SingleAsync(token);
            account.CustomerId.ShouldBe(42);
            account.Email.ShouldBe("legacy@example.test");
            (await context.Customers.AsNoTracking().SingleAsync(token)).Id.ShouldBe(account.CustomerId);

            var sequence = await context.DocumentSequences.AsNoTracking().SingleAsync(
                item => item.BranchId == branch.Id && item.DocType == DocumentType.CustomerPayment, token);
            sequence.Prefix.ShouldBe("CP");
            sequence.Year.ShouldBe((short)0);
            sequence.LastNumber.ShouldBe(0L);
        }
        finally
        {
            await context.Database.EnsureDeletedAsync(CancellationToken.None);
        }
    }
}
