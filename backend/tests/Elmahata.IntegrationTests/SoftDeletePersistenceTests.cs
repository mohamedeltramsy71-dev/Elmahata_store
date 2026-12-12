using Elmahata.Application.Abstractions;
using Elmahata.Domain.Customers;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public class SoftDeletePersistenceTests : DatabaseTest
{
    public SoftDeletePersistenceTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Removed_account_stays_in_the_database_and_is_hidden()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var account = new CustomerAccount { Email = "a@example.com" };

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var customer = new Customer
            {
                FullName = "Test Customer",
                SearchName = "test customer",
                Phone = "01012345678",
                NormalizedPhone = "+201012345678",
            };
            context.Customers.Add(customer);
            await context.SaveChangesAsync(cancellationToken);

            account.CustomerId = customer.Id;
            context.CustomerAccounts.Add(account);
            await context.SaveChangesAsync(cancellationToken);
        }

        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = 7;

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<IAppDbContext>();
            var loaded = await context.CustomerAccounts
                .SingleAsync(item => item.Id == account.Id, cancellationToken);
            context.CustomerAccounts.Remove(loaded);
            await context.SaveChangesAsync(cancellationToken);
        }

        await using var readScope = CreateScope();
        var accounts = readScope.ServiceProvider.GetRequiredService<IAppDbContext>().CustomerAccounts;

        (await accounts.AnyAsync(cancellationToken)).ShouldBeFalse();

        var saved = await accounts
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(item => item.Id == account.Id, cancellationToken);

        saved.IsDeleted.ShouldBeTrue();
        saved.DeletedAtUtc.ShouldNotBeNull();
        saved.UpdatedById.ShouldBe(7);
        saved.UpdatedAtUtc.ShouldNotBeNull();
    }
}
