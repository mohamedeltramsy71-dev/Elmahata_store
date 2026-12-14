using Elmahata.Application.Abstractions;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class ShippingRowLockTests(ApiFactory factory) : DatabaseTest(factory)
{
    [Fact]
    public async Task Locks_require_a_transaction_and_accept_missing_rows()
    {
        var token = TestContext.Current.CancellationToken;
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var locks = scope.ServiceProvider.GetRequiredService<IShippingRowLocks>();
        await Should.ThrowAsync<InvalidOperationException>(() => locks.RatesAsync(1, 1, token));
        await Should.ThrowAsync<InvalidOperationException>(() => locks.OrdersAsync(1, [1], token));
        await Should.ThrowAsync<InvalidOperationException>(() => locks.SettlementsAsync(1, [1], token));
        await Should.ThrowAsync<InvalidOperationException>(() => locks.CarrierBalanceAsync(1, 1, token));

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await locks.RatesAsync(1, 1, token);
        await locks.OrdersAsync(1, [2, 1, 2], token);
        await locks.SettlementsAsync(1, [2, 1, 2], token);
        await locks.CarrierBalanceAsync(1, 1, token);
        await using var otherScope = CreateScope();
        var otherDb = otherScope.ServiceProvider.GetRequiredService<AppDbContext>();
        var otherLocks = otherScope.ServiceProvider.GetRequiredService<IShippingRowLocks>();
        await using var otherTransaction = await otherDb.Database.BeginTransactionAsync(token);
        await otherDb.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 500;", token);
        (await Should.ThrowAsync<SqlException>(() => otherLocks.RatesAsync(1, 1, token))).Number.ShouldBe(1222);
        (await Should.ThrowAsync<SqlException>(() => otherLocks.CarrierBalanceAsync(1, 1, token))).Number.ShouldBe(1222);
        await otherDb.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT -1;", token);
        await otherTransaction.RollbackAsync(token);

        await transaction.RollbackAsync(token);
    }
}
