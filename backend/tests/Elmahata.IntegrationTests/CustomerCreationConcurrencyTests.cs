using Elmahata.Application.Abstractions;
using Elmahata.Application.Customers;
using Elmahata.Domain.Customers;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class CustomerCreationConcurrencyTests(ApiFactory factory) : DatabaseTest(factory)
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Serializable_customer_creation_reconciles_two_missing_phone_lookups(bool samePhone)
    {
        const string firstPhone = "01000000001";
        string secondPhone = samePhone ? "+20 1000000001" : "01000000002";
        EgyptianPhone.TryNormalize(firstPhone, out var firstNormalized).ShouldBeTrue();
        EgyptianPhone.TryNormalize(secondPhone, out var secondNormalized).ShouldBeTrue();
        await using var firstScope = CreateScope();
        await using var secondScope = CreateScope();
        var firstDb = firstScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var firstTransaction = await firstDb.BeginConsistentReadAsync(Token);
        await using var secondTransaction = await secondDb.BeginConsistentReadAsync(Token);

        if (samePhone)
        {
            // Hold the exact phone lock in the first transaction and prove the other session
            // reports the existing retryable conflict while that lock is held.
            (await firstDb.TryLockCustomerPhoneForCreationAsync(firstNormalized, Token)).ShouldBeTrue();
            var blocked = await secondScope.ServiceProvider.GetRequiredService<CustomerService>().CreateAsync(new()
            {
                FullName = "Concurrent customer", Phone = secondPhone,
            }, Token);
            blocked.IsSuccess.ShouldBeFalse();
            blocked.Error!.Code.ShouldBe(Elmahata.Application.Common.ErrorCodes.LockConflict);

            var winner = await CreateAndCommitAsync(firstScope.ServiceProvider, firstTransaction, firstPhone);
            var replay = await CreateAndCommitAsync(secondScope.ServiceProvider, secondTransaction, secondPhone);
            winner.Created.ShouldBeTrue();
            replay.Created.ShouldBeFalse();
            replay.Customer.Id.ShouldBe(winner.Customer.Id);
            (await firstDb.Customers.CountAsync(Token)).ShouldBe(1);
            return;
        }

        // Both distinct keys in the empty index must be lockable before either inserts.
        (await firstDb.TryLockCustomerPhoneForCreationAsync(firstNormalized, Token)).ShouldBeTrue();
        (await secondDb.TryLockCustomerPhoneForCreationAsync(secondNormalized, Token)).ShouldBeTrue();
        (await firstDb.CustomersForCreation(firstNormalized).AnyAsync(Token)).ShouldBeFalse();
        (await secondDb.CustomersForCreation(secondNormalized).AnyAsync(Token)).ShouldBeFalse();
        var results = await Task.WhenAll(
            CreateAndCommitAsync(firstScope.ServiceProvider, firstTransaction, firstPhone),
            CreateAndCommitAsync(secondScope.ServiceProvider, secondTransaction, secondPhone));

        results.Count(result => result.Created).ShouldBe(2);
        results.Select(result => result.Customer.Id).Distinct().Count().ShouldBe(2);
        (await firstDb.Customers.CountAsync(Token)).ShouldBe(2);
    }

    [Fact]
    public async Task Serializable_customer_lookup_keeps_an_existing_customer_locked_until_commit()
    {
        await using var firstScope = CreateScope();
        await using var secondScope = CreateScope();
        var first = firstScope.ServiceProvider;
        var firstDb = first.GetRequiredService<AppDbContext>();
        var secondDb = secondScope.ServiceProvider.GetRequiredService<AppDbContext>();
        const string phone = "01000000001";
        EgyptianPhone.TryNormalize(phone, out var normalized).ShouldBeTrue();
        var created = await first.GetRequiredService<CustomerService>().CreateAsync(new()
        {
            FullName = "Customer lock test", Phone = phone,
        }, Token);
        created.IsSuccess.ShouldBeTrue();
        int id = created.Value.Customer.Id;

        await using var transaction = await firstDb.BeginConsistentReadAsync(Token);
        (await firstDb.CustomersForCreation(normalized).AsNoTracking().SingleAsync(Token)).IsActive.ShouldBeTrue();
        await secondDb.Database.OpenConnectionAsync(Token);
        try
        {
            await secondDb.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 300;", Token);
            var exception = await Should.ThrowAsync<Exception>(() => secondDb.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE [dbo].[Customers] SET [IsActive] = 0 WHERE [Id] = {id}", Token));
            first.GetRequiredService<ISaveConflictDetector>().Detect(exception).ShouldBe(SaveConflict.LockConflict);
        }
        finally
        {
            await secondDb.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT -1;", Token);
            await secondDb.Database.CloseConnectionAsync();
        }
        await transaction.CommitAsync(Token);
        (await secondDb.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE [dbo].[Customers] SET [IsActive] = 0 WHERE [Id] = {id}", Token)).ShouldBe(1);
    }

    private static async Task<CustomerCreation> CreateAndCommitAsync(IServiceProvider services,
        IDbContextTransaction transaction, string phone)
    {
        var result = await services.GetRequiredService<CustomerService>().CreateAsync(new()
        {
            FullName = "Concurrent customer", Phone = phone,
        }, Token);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        await transaction.CommitAsync(Token);
        return result.Value;
    }
}
