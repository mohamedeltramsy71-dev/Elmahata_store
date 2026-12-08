using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Application.Stock;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>Seeding and helpers of the tests of counting sessions.</summary>
public abstract class StockCountTestBase : CatalogTestBase
{
    protected const string FrozenCode = "stock_frozen_by_count";

    protected StockCountTestBase(ApiFactory factory)
        : base(factory)
    {
    }

    protected int Main { get; private set; }

    protected int OwnerId { get; private set; }

    /// <summary>Seeds the permissions, the owner and the main branch, and signs the owner in.</summary>
    protected async Task PrepareAsync()
    {
        await SeedAsync();
        OwnerId = (await ReadyOwnerAsync()).Id;
        Main = await MainBranchAsync();
        SignInOwner();
    }

    protected void SignInOwner()
    {
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = OwnerId;
        Factory.CurrentUser.BranchId = null;
        Factory.CurrentUser.HasAllBranchAccess = true;
    }

    protected void SignInBranchStaff(int userId, int? branchId)
    {
        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.UserId = userId;
        Factory.CurrentUser.BranchId = branchId;
        Factory.CurrentUser.HasAllBranchAccess = false;
    }

    /// <summary>Works in one branch only, with exactly the permissions given.</summary>
    protected async Task<User> AddBranchStaffAsync(int branchId, params string[] permissions)
    {
        var user = await AddStaffAsync(UserType.DesktopStaff);

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await context.Users.SingleAsync(item => item.Id == user.Id, Token)).BranchId = branchId;
            await context.SaveChangesAsync(Token);
        }

        user.BranchId = branchId;

        foreach (var permission in permissions)
        {
            await SetPermissionAsync(user.Id, permission, PermissionEffect.Allow);
        }

        return user;
    }

    protected async Task<int> MainBranchAsync()
    {
        await using var scope = CreateScope();

        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().Branches
            .Where(branch => branch.IsMain)
            .Select(branch => branch.Id)
            .SingleAsync(Token);
    }

    /// <summary>A branch with its numbering, as the branch service creates it.</summary>
    protected async Task<int> AddBranchAsync(string name)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = new Branch { Name = name };
        context.Branches.Add(branch);
        await context.SaveChangesAsync(Token);
        context.DocumentSequences.AddRange(DefaultDocumentSequences.Create(branch.Id));
        await context.SaveChangesAsync(Token);

        return branch.Id;
    }

    protected async Task<int> AddCategoryAsync(string name, int? parentId = null)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var parentPath = parentId is { } parent
            ? await context.Categories.Where(item => item.Id == parent).Select(item => item.Path).SingleAsync(Token)
            : "/";
        var category = new Category { Name = name, ParentId = parentId, Path = parentPath };
        context.Categories.Add(category);
        await context.SaveChangesAsync(Token);
        category.Path = $"{parentPath}{Text(category.Id)}/";
        await context.SaveChangesAsync(Token);

        return category.Id;
    }

    protected async Task<int> AddVariantAsync(
        string name,
        int? categoryId = null,
        bool active = true,
        bool productActive = true,
        bool serialTracked = false)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var product = new Product
        {
            Name = name,
            SearchText = name.ToLowerInvariant(),
            CategoryId = categoryId,
            IsActive = productActive,
            IsSerialTracked = serialTracked,
        };
        product.Variants.Add(new ProductVariant
        {
            AttributesKey = string.Empty,
            DisplayName = name,
            SearchText = name.ToLowerInvariant(),
            IsDefault = true,
            IsActive = active,
            SalePrice = 10m,
            MinSalePrice = 5m,
        });
        context.Products.Add(product);
        await context.SaveChangesAsync(Token);

        return product.Variants.Single().Id;
    }

    /// <summary>Puts goods and storage in a branch through the stock service.</summary>
    protected async Task StockAsync(int branch, int variant, int goods, int storage = 0)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var service = scope.ServiceProvider.GetRequiredService<IStockService>();

        if (goods > 0)
        {
            (await service.MoveAsync(Move(branch, StockMovementType.OpeningBalance, StockLocation.Goods, variant, goods, 10m), Token))
                .IsSuccess.ShouldBeTrue();
        }

        if (storage > 0)
        {
            (await service.MoveAsync(Move(branch, StockMovementType.PurchaseIn, StockLocation.Storage, variant, storage, 10m), Token))
                .IsSuccess.ShouldBeTrue();
        }

        await transaction.CommitAsync(Token);
    }

    protected static StockMoveRequest Move(
        int branch,
        StockMovementType type,
        StockLocation location,
        int variant,
        int quantity,
        decimal? cost = null) =>
        new(branch, type, location, [new StockLine(variant, quantity, cost)]);

    protected static StartStockCountRequest Full(int branch, StockLocation location = StockLocation.Goods) =>
        new() { BranchId = branch, Location = location, Scope = StockCountScope.Full };

    protected static StartStockCountRequest Selected(int branch, params int[] variants) =>
        new()
        {
            BranchId = branch,
            Location = StockLocation.Goods,
            Scope = StockCountScope.Selected,
            VariantIds = variants,
        };

    protected static StartStockCountRequest WithNotes(StartStockCountRequest request, string? notes) =>
        new()
        {
            BranchId = request.BranchId,
            Location = request.Location,
            Scope = request.Scope,
            CategoryId = request.CategoryId,
            VariantIds = request.VariantIds,
            Notes = notes,
        };

    protected static StartStockCountRequest ByCategory(int branch, int category) =>
        new()
        {
            BranchId = branch,
            Location = StockLocation.Goods,
            Scope = StockCountScope.Category,
            CategoryId = category,
        };

    /// <summary>Commits only what succeeded, as the idempotency filter does.</summary>
    protected async Task<Result<StockCountListItem>> StartAsync(StartStockCountRequest request)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await scope.ServiceProvider.GetRequiredService<StockCountService>().StartAsync(request, Token);

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(Token);
        }

        return result;
    }

    protected async Task<StockCountListItem> StartOkAsync(StartStockCountRequest request)
    {
        var result = await StartAsync(request);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result.Value;
    }

    protected async Task<Result<StockCountListItem>> CancelAsync(int id)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await scope.ServiceProvider.GetRequiredService<StockCountService>().CancelAsync(id, Token);

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(Token);
        }

        return result;
    }

    protected async Task<Result<IReadOnlyList<StockMovementResult>>> TryMoveAsync(StockMoveRequest request) =>
        await InTransactionAsync(service => service.MoveAsync(request, Token));

    protected async Task<Result<IReadOnlyList<StockMovementResult>>> TryTransferAsync(
        int branch,
        StockLocation from,
        StockLocation to,
        params StockLine[] lines) =>
        await InTransactionAsync(service => service.TransferAsync(new StockTransferRequest(branch, from, to, lines), Token));

    protected async Task<Result> TryReserveAsync(int branch, int variant, int quantity) =>
        await InTransactionAsync(service => service.ReserveAsync(new StockReserveRequest(branch, [new StockLine(variant, quantity)]), Token));

    protected async Task<Result> TryReleaseAsync(int branch, int variant, int quantity) =>
        await InTransactionAsync(service => service.ReleaseAsync(new StockReserveRequest(branch, [new StockLine(variant, quantity)]), Token));

    protected async Task<T> InTransactionAsync<T>(Func<IStockService, Task<T>> action)
        where T : Result
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await action(scope.ServiceProvider.GetRequiredService<IStockService>());

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(Token);
        }

        return result;
    }

    protected static CountLineEntry Line(int variant, int quantity, string? reason = null) =>
        new() { VariantId = variant, CountedQuantity = quantity, Reason = reason };

    protected static CountLineEntry Scan(int variant, string? reason, params string[] serials) =>
        new() { VariantId = variant, Serials = serials, Reason = reason };

    protected async Task<Result<StockCountLinesResult>> EnterAsync(int count, params CountLineEntry[] lines)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await scope.ServiceProvider.GetRequiredService<StockCountEntryService>()
            .SaveAsync(count, new CountLinesRequest { Lines = lines }, Token);

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(Token);
        }

        return result;
    }

    protected async Task<StockCountLinesResult> EnterOkAsync(int count, params CountLineEntry[] lines)
    {
        var result = await EnterAsync(count, lines);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result.Value;
    }

    protected async Task<Result<StockCountPostResult>> PostCountAsync(int count)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await scope.ServiceProvider.GetRequiredService<StockCountPostingService>().PostAsync(count, Token);

        if (result.IsSuccess)
        {
            await transaction.CommitAsync(Token);
        }

        return result;
    }

    protected async Task<StockCountPostResult> PostOkAsync(int count)
    {
        var result = await PostCountAsync(count);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);

        return result.Value;
    }

    /// <summary>Registers pieces of a serial tracked variant, which also raises its quantity.</summary>
    protected async Task RegisterUnitsAsync(int branch, int variant, StockLocation location, params string[] serials)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await context.Database.BeginTransactionAsync(Token);
        var result = await scope.ServiceProvider.GetRequiredService<IProductUnitService>().RegisterAsync(
            new RegisterUnitsRequest(
                branch,
                StockMovementType.PurchaseIn,
                location,
                serials.Select(serial => new UnitEntry(variant, serial, null, ProductUnitCondition.New, 10m)).ToList()),
            Token);
        result.IsSuccess.ShouldBeTrue(result.Error?.Message);
        await transaction.CommitAsync(Token);
    }

    protected async Task<ProductUnit> UnitAsync(string serial) =>
        await ReadAsync(context => context.ProductUnits
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(unit => unit.Serial1 == serial, Token));

    protected async Task SetUnitAsync(string serial, Action<ProductUnit> change)
    {
        await ReadAsync(async context =>
        {
            var unit = await context.ProductUnits.IgnoreQueryFilters().SingleAsync(item => item.Serial1 == serial, Token);
            change(unit);
            await context.SaveChangesAsync(Token);

            return 0;
        });
    }

    protected async Task<List<StockMovement>> MovementsAsync(int variant, StockMovementType type) =>
        await ReadAsync(context => context.StockMovements
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(movement => movement.VariantId == variant && movement.Type == type)
            .OrderBy(movement => movement.Id)
            .ToListAsync(Token));

    protected async Task<StockCount> CountAsync(int id) =>
        await ReadAsync(context => context.StockCounts.IgnoreQueryFilters().AsNoTracking().SingleAsync(item => item.Id == id, Token));

    protected async Task<List<StockCountLine>> LinesAsync(int id) =>
        await ReadAsync(context => context.StockCountLines
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(line => line.StockCountId == id)
            .OrderBy(line => line.VariantId)
            .ToListAsync(Token));

    protected async Task<int> LineCountAsync() =>
        await ReadAsync(context => context.StockCountLines.IgnoreQueryFilters().CountAsync(Token));

    protected async Task<int> CountsAsync() =>
        await ReadAsync(context => context.StockCounts.IgnoreQueryFilters().CountAsync(Token));

    protected async Task<int> GoodsAsync(int variant, int branch) =>
        await ReadAsync(async context =>
            (await context.StockLevels.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(level => level.VariantId == variant && level.BranchId == branch, Token))?.Quantity ?? 0);

    protected async Task<int> StorageAsync(int variant, int branch) =>
        await ReadAsync(async context =>
            (await context.StorageLevels.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(level => level.VariantId == variant && level.BranchId == branch, Token))?.Quantity ?? 0);

    protected async Task<int> ReservedAsync(int variant, int branch) =>
        await ReadAsync(async context =>
            (await context.StockLevels.IgnoreQueryFilters().AsNoTracking()
                .SingleOrDefaultAsync(level => level.VariantId == variant && level.BranchId == branch, Token))?.ReservedQuantity ?? 0);

    protected async Task<int> MovementCountAsync() =>
        await ReadAsync(context => context.StockMovements.IgnoreQueryFilters().CountAsync(Token));

    protected async Task<T> ReadAsync<T>(Func<AppDbContext, Task<T>> query)
    {
        await using var scope = CreateScope();

        return await query(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }
}
