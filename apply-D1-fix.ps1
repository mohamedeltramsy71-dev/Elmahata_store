$ErrorActionPreference = 'Stop'
$branch = git branch --show-current
if ($branch -ne 'g2-phase-d-stock') { throw "Wrong branch: $branch" }
if (-not (Test-Path 'backend/src')) { throw 'Run this script from the repository root.' }
$files = [ordered]@{}
$old = @{}
$files['backend/tests/Elmahata.IntegrationTests/StockRowLockTests.cs'] = @'
using Elmahata.Application.Abstractions;
using Elmahata.Application.Stock;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>The stock lock on the real database, with transactions that really wait for each other.</summary>
[Collection(DatabaseTestGroup.Name)]
public class StockRowLockTests : DatabaseTest
{
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(800);
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    public StockRowLockTests(ApiFactory factory)
        : base(factory)
    {
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Locking_needs_a_transaction()
    {
        await using var scope = CreateScope();
        var rowLock = scope.ServiceProvider.GetRequiredService<IStockRowLock>();

        await Should.ThrowAsync<InvalidOperationException>(
            () => rowLock.LockAsync([StockLockTarget.Goods(1, 1)], Token));
    }

    [Fact]
    public async Task Locking_nothing_is_fine_and_every_kind_of_row_can_be_locked()
    {
        var (branch, variants) = await SeedAsync(1);
        await using var session = await Session.StartAsync(this);

        await session.Lock.LockAsync([], Token);
        await session.Lock.LockAsync(
            [
                StockLockTarget.CompanyCost(variants[0]),
                StockLockTarget.BranchCost(variants[0], branch),
                StockLockTarget.Storage(variants[0], branch),
                StockLockTarget.Goods(variants[0], branch),
            ],
            Token);

        await session.CommitAsync();
    }

    [Fact]
    public async Task A_second_transaction_waits_for_the_first_to_end()
    {
        var (branch, variants) = await SeedAsync(1, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);

        var waiting = second.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        var finishedEarly = await Task.WhenAny(waiting, Task.Delay(Wait, Token)) == waiting;
        await first.CommitAsync();
        await waiting.WaitAsync(Limit, Token);

        finishedEarly.ShouldBeFalse();
        await second.CommitAsync();
    }

    [Fact]
    public async Task Different_rows_do_not_wait_for_each_other()
    {
        var (branch, variants) = await SeedAsync(2, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);

        await second.Lock.LockAsync([StockLockTarget.Goods(variants[1], branch)], Token)
            .WaitAsync(Limit, Token);
        var other = second.Lock.LockAsync([StockLockTarget.Storage(variants[0], branch)], Token);
        var finishedEarly = await Task.WhenAny(other, Task.Delay(Wait, Token)) == other;

        finishedEarly.ShouldBeTrue();
        await first.CommitAsync();
        await second.CommitAsync();
    }

    [Fact]
    public async Task A_row_that_does_not_exist_yet_is_locked_so_only_one_operation_creates_it()
    {
        var (branch, variants) = await SeedAsync(1);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);

        var waiting = second.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        var finishedEarly = await Task.WhenAny(waiting, Task.Delay(Wait, Token)) == waiting;
        first.Context.StockLevels.Add(new StockLevel
        {
            VariantId = variants[0],
            BranchId = branch,
            Quantity = 5,
            UpdatedAtUtc = DateTime.UtcNow,
        });
        await first.Context.SaveChangesAsync(Token);
        await first.CommitAsync();
        await waiting.WaitAsync(Limit, Token);

        finishedEarly.ShouldBeFalse();
        var level = await second.Context.StockLevels.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(item => item.VariantId == variants[0], Token);
        level.Quantity.ShouldBe(5);
        await second.CommitAsync();
    }

    [Fact]
    public async Task Rows_given_in_opposite_orders_never_deadlock()
    {
        var (branch, variants) = await SeedAsync(2, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        var targets = new[]
        {
            StockLockTarget.Goods(variants[0], branch),
            StockLockTarget.Goods(variants[1], branch),
        };

        var one = first.Lock.LockAsync(targets, Token);
        var two = second.Lock.LockAsync(targets.Reverse(), Token);
        await Task.WhenAny(one, two).WaitAsync(Limit, Token);
        var winner = one.IsCompleted ? first : second;
        var other = one.IsCompleted ? two : one;
        await winner.CommitAsync();
        await other.WaitAsync(Limit, Token);
        await one;
        await two;
    }

    [Fact]
    public async Task A_deadlock_is_a_lock_conflict()
    {
        var (branch, variants) = await SeedAsync(2, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        await second.Lock.LockAsync([StockLockTarget.Goods(variants[1], branch)], Token);

        // Each one now asks for the row of the other.
        var one = first.Lock.LockAsync([StockLockTarget.Goods(variants[1], branch)], Token);
        var two = second.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        var failures = new List<Exception>();

        foreach (var task in new[] { one, two })
        {
            try
            {
                await task.WaitAsync(Limit, Token);
            }
            catch (SqlException exception)
            {
                failures.Add(exception);
            }
        }

        failures.ShouldHaveSingleItem();
        failures[0].ShouldBeOfType<SqlException>().Number.ShouldBe(1205);
        first.Scope.ServiceProvider.GetRequiredService<ISaveConflictDetector>()
            .Detect(failures[0])
            .ShouldBe(SaveConflict.LockConflict);
    }

    [Fact]
    public async Task A_lock_timeout_is_a_lock_conflict()
    {
        var (branch, variants) = await SeedAsync(1, withLevels: true);
        await using var first = await Session.StartAsync(this);
        await using var second = await Session.StartAsync(this);
        await first.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token);
        await second.Context.Database.ExecuteSqlRawAsync("SET LOCK_TIMEOUT 300", Token);

        var exception = await Should.ThrowAsync<SqlException>(
            () => second.Lock.LockAsync([StockLockTarget.Goods(variants[0], branch)], Token));

        exception.Number.ShouldBe(1222);
        second.Scope.ServiceProvider.GetRequiredService<ISaveConflictDetector>()
            .Detect(exception)
            .ShouldBe(SaveConflict.LockConflict);
    }

    private async Task<(int Branch, List<int> Variants)> SeedAsync(int variantCount, bool withLevels = false)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = "Lock branch" };
        var products = new List<Product>();

        for (var index = 0; index < variantCount; index++)
        {
            var name = $"Product {index}";
            var product = new Product { Name = name, SearchText = name.ToLowerInvariant() };
            product.Variants.Add(new ProductVariant
            {
                AttributesKey = string.Empty,
                DisplayName = name,
                SearchText = name.ToLowerInvariant(),
                IsDefault = true,
                SalePrice = 10m,
                MinSalePrice = 5m,
            });
            products.Add(product);
        }

        context.Branches.Add(branch);
        context.Products.AddRange(products);
        await context.SaveChangesAsync(Token);

        var variants = products.Select(product => product.Variants.Single().Id).ToList();

        if (withLevels)
        {
            foreach (var variant in variants)
            {
                context.StockLevels.Add(new StockLevel
                {
                    VariantId = variant,
                    BranchId = branch.Id,
                    Quantity = 10,
                    UpdatedAtUtc = DateTime.UtcNow,
                });
                context.StorageLevels.Add(new StorageLevel
                {
                    VariantId = variant,
                    BranchId = branch.Id,
                    Quantity = 10,
                    UpdatedAtUtc = DateTime.UtcNow,
                });
            }

            await context.SaveChangesAsync(Token);
        }

        return (branch.Id, variants);
    }

    // One operation: its own scope, connection and transaction.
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
            Lock = scope.ServiceProvider.GetRequiredService<IStockRowLock>();
        }

        public AsyncServiceScope Scope { get; }

        public AppDbContext Context { get; }

        public IStockRowLock Lock { get; }

        public static async Task<Session> StartAsync(StockRowLockTests test)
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
'@
$old['backend/tests/Elmahata.IntegrationTests/StockRowLockTests.cs'] = '38BD39106FCFEB0CABBA48BD4C439DD7A352D1F3A3D9372DCAF162417BBCA6CB'

# Check everything before writing anything.
$sha = [Security.Cryptography.SHA256]::Create()
foreach ($path in $files.Keys) {
    $full = Join-Path (Get-Location) $path
    if ($old.ContainsKey($path)) {
        if (-not (Test-Path $full)) { throw "Missing: $path" }
        $text = [IO.File]::ReadAllText($full).Replace("`r`n", "`n").TrimEnd()
        $hash = [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($text))).Replace('-', '')
        if ($hash -ne $old[$path]) { throw "Unexpected content, nothing was written: $path" }
    }
    elseif (Test-Path $full) { throw "Already exists, nothing was written: $path" }
}
$utf8 = New-Object Text.UTF8Encoding $false
foreach ($path in $files.Keys) {
    $full = Join-Path (Get-Location) $path
    New-Item -ItemType Directory -Force -Path (Split-Path $full) | Out-Null
    [IO.File]::WriteAllText($full, ($files[$path] -replace "`r?`n", "`r`n") + "`r`n", $utf8)
}
Write-Host "Written: $($files.Count) files"
