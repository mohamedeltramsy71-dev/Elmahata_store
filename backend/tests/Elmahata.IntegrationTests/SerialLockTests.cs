using Elmahata.Application.Abstractions;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The serial lock on the real database, with transactions that really wait for each other.</summary>
[Collection(DatabaseTestGroup.Name)]
public class SerialLockTests : DatabaseTest
{
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public SerialLockTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Serial_lock_treats_quote_and_wildcard_characters_as_literal_values()
    {
        await using var session = await Session.StartAsync(this);
        var before = await session.Context.ProductUnits.CountAsync(Token);
        // The low-level SQL boundary accepts a literal independently of API validation.
        await Should.NotThrowAsync(() => session.Lock.LockAsync(["F2'quote%_"], Token));
        (await session.Context.ProductUnits.CountAsync(Token)).ShouldBe(before);
    }

    [Fact]
    public async Task Locking_needs_a_transaction()
    {
        await using var scope = CreateScope();
        var serialLock = scope.ServiceProvider.GetRequiredService<ISerialLock>();

        await Should.ThrowAsync<InvalidOperationException>(() => serialLock.LockAsync(["350000000000014"], Token));
    }

    [Fact]
    public async Task Locking_nothing_is_fine()
    {
        await using var first = await Session.StartAsync(this);

        await Should.NotThrowAsync(() => first.Lock.LockAsync([], Token));
    }

    [Fact]
    public async Task A_number_that_does_not_exist_yet_is_locked_too()
    {
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync(["350000000000014"], Token);
        await second.Context.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 300", Token);

        var exception = await Should.ThrowAsync<SqlException>(
            () => second.Lock.LockAsync(["350000000000014"], Token));

        exception.Number.ShouldBe(1222);
        second.Scope.ServiceProvider.GetRequiredService<ISaveConflictDetector>()
            .Detect(exception)
            .ShouldBe(SaveConflict.LockConflict);
    }

    [Fact]
    public async Task A_second_request_waits_until_the_first_ends()
    {
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync(["SN-WAIT"], Token);

        var waiting = second.Lock.LockAsync(["SN-WAIT"], Token);

        await Task.Delay(Wait, Token);
        waiting.IsCompleted.ShouldBeFalse();
        await first.CommitAsync();
        await Should.NotThrowAsync(() => waiting.WaitAsync(Limit, Token));
    }

    [Fact]
    public async Task The_same_number_in_another_letter_case_is_the_same_lock()
    {
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync(["abc-1"], Token);
        await second.Context.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 300", Token);

        var exception = await Should.ThrowAsync<SqlException>(() => second.Lock.LockAsync(["ABC-1"], Token));

        exception.Number.ShouldBe(1222);
    }

    [Fact]
    public async Task A_number_locked_as_a_second_number_blocks_the_same_number_as_a_first_one()
    {
        await using var seed = CreateScope();
        var context = seed.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Elmahata.Domain.Branches.Branch { Name = "Serial lock branch" };
        var product = new Elmahata.Domain.Catalog.Product { Name = "Phone", SearchText = "phone", IsSerialTracked = true };
        product.Variants.Add(new Elmahata.Domain.Catalog.ProductVariant
        {
            AttributesKey = string.Empty,
            DisplayName = "Phone",
            SearchText = "phone",
            IsDefault = true,
            SalePrice = 1m,
            MinSalePrice = 1m,
        });
        context.Branches.Add(branch);
        context.Products.Add(product);
        await context.SaveChangesAsync(Token);
        context.ProductUnits.Add(new Elmahata.Domain.Inventory.ProductUnit
        {
            VariantId = product.Variants.Single().Id,
            BranchId = branch.Id,
            Location = Elmahata.Domain.Inventory.StockLocation.Goods,
            Serial1 = "350000000000014",
            Serial2 = "350000000000022",
            Status = Elmahata.Domain.Inventory.ProductUnitStatus.InStock,
            Condition = Elmahata.Domain.Inventory.ProductUnitCondition.New,
        });
        await context.SaveChangesAsync(Token);

        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync(["350000000000022"], Token);
        await second.Context.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 300", Token);

        var exception = await Should.ThrowAsync<SqlException>(
            () => second.Lock.LockAsync(["350000000000022"], Token));

        exception.Number.ShouldBe(1222);
    }

    [Fact]
    public async Task Two_requests_with_the_same_numbers_in_opposite_order_do_not_deadlock()
    {
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);

        var one = Task.Run(async () =>
        {
            await first.Lock.LockAsync(["SN-A", "SN-B", "SN-C"], Token);
            await Task.Delay(Wait, Token);
            await first.CommitAsync();
        }, Token);
        var two = Task.Run(async () =>
        {
            await second.Lock.LockAsync(["SN-C", "SN-B", "SN-A"], Token);
            await second.CommitAsync();
        }, Token);

        await Should.NotThrowAsync(() => Task.WhenAll(one, two).WaitAsync(Limit, Token));
    }

    private sealed class Session : IAsyncDisposable
    {
        private readonly Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction _transaction;

        private Session(
            AsyncServiceScope scope,
            Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction)
        {
            Scope = scope;
            _transaction = transaction;
            Context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Lock = scope.ServiceProvider.GetRequiredService<ISerialLock>();
        }

        public AsyncServiceScope Scope { get; }

        public AppDbContext Context { get; }

        public ISerialLock Lock { get; }

        public static async Task<Session> StartAsync(SerialLockTests test)
        {
            var scope = test.CreateScope();
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var transaction = await context.Database.BeginTransactionAsync(Token);

            return new Session(scope, transaction);
        }

        public Task CommitAsync() => _transaction.CommitAsync(Token);

        public async ValueTask DisposeAsync()
        {
            await _transaction.DisposeAsync();
            await Scope.DisposeAsync();
        }
    }
}
