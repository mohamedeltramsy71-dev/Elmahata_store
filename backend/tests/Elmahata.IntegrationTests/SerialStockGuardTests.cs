using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Inventory;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

/// <summary>A variant followed by serial number changes only with its pieces.</summary>
[Collection(DatabaseTestGroup.Name)]
public class SerialStockGuardTests : CatalogTestBase
{
    public SerialStockGuardTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Theory]
    [InlineData(StockMovementType.OpeningBalance, 10)]
    [InlineData(StockMovementType.PurchaseIn, 10)]
    [InlineData(StockMovementType.AdjustmentIn, null)]
    [InlineData(StockMovementType.StocktakeIn, null)]
    [InlineData(StockMovementType.SaleReturnIn, null)]
    [InlineData(StockMovementType.AdjustmentOut, null)]
    [InlineData(StockMovementType.StocktakeOut, null)]
    [InlineData(StockMovementType.SaleOut, null)]
    [InlineData(StockMovementType.PurchaseReturnOut, null)]
    public async Task A_bare_quantity_of_a_serial_variant_is_refused_for_every_type(StockMovementType type, int? cost)
    {
        var (branch, tracked, _) = await SeedVariantsAsync();

        var result = await InTransactionAsync(service => service.MoveAsync(
            new StockMoveRequest(branch, type, StockLocation.Goods, [new StockLine(tracked, 1, cost)]),
            Token));

        result.Error!.Code.ShouldBe("serial_tracked");
        result.Error.Type.ShouldBe(ErrorType.Conflict);
        await NothingSavedAsync(tracked, branch);
    }

    [Fact]
    public async Task A_transfer_of_a_serial_variant_by_quantity_is_refused()
    {
        var (branch, tracked, _) = await SeedVariantsAsync();

        var toStorage = await InTransactionAsync(service => service.TransferAsync(
            new StockTransferRequest(branch, StockLocation.Goods, StockLocation.Storage, [new StockLine(tracked, 1)]),
            Token));
        var toGoods = await InTransactionAsync(service => service.TransferAsync(
            new StockTransferRequest(branch, StockLocation.Storage, StockLocation.Goods, [new StockLine(tracked, 1)]),
            Token));

        toStorage.Error!.Code.ShouldBe("serial_tracked");
        toGoods.Error!.Code.ShouldBe("serial_tracked");
        await NothingSavedAsync(tracked, branch);
    }

    [Fact]
    public async Task A_plain_variant_still_moves_by_quantity()
    {
        var (branch, _, plain) = await SeedVariantsAsync();

        var moved = await InTransactionAsync(service => service.MoveAsync(
            new StockMoveRequest(branch, StockMovementType.PurchaseIn, StockLocation.Goods, [new StockLine(plain, 5, 3m)]),
            Token));
        var transferred = await InTransactionAsync(service => service.TransferAsync(
            new StockTransferRequest(branch, StockLocation.Goods, StockLocation.Storage, [new StockLine(plain, 2)]),
            Token));

        moved.IsSuccess.ShouldBeTrue();
        transferred.IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task One_serial_line_refuses_a_whole_request_of_plain_lines()
    {
        var (branch, tracked, plain) = await SeedVariantsAsync();

        var result = await InTransactionAsync(service => service.MoveAsync(
            new StockMoveRequest(
                branch,
                StockMovementType.PurchaseIn,
                StockLocation.Goods,
                [new StockLine(plain, 5, 3m), new StockLine(tracked, 1, 3m)]),
            Token));

        result.Error!.Code.ShouldBe("serial_tracked");
        await NothingSavedAsync(plain, branch);
        await NothingSavedAsync(tracked, branch);
    }

    [Fact]
    public async Task A_piece_line_must_be_one_piece()
    {
        var (branch, tracked, _) = await SeedVariantsAsync();
        var unit = new ProductUnit { VariantId = tracked, BranchId = branch, Serial1 = "SN-1", Status = ProductUnitStatus.InStock };

        var result = await InTransactionAsync(service => service.MoveAsync(
            new StockMoveRequest(
                branch,
                StockMovementType.PurchaseIn,
                StockLocation.Goods,
                [new StockLine(tracked, 2, 3m) { Unit = unit }]),
            Token));

        result.Error!.Type.ShouldBe(ErrorType.Validation);
        await NothingSavedAsync(tracked, branch);
    }

    [Fact]
    public async Task The_adjust_endpoint_refuses_a_serial_variant()
    {
        using var owner = await OwnerClientAsync();
        var (_, tracked, _) = await SeedVariantsAsync();

        using var up = await PostAsync(owner, "adjust", new { variantId = tracked, location = "goods", direction = "increase", quantity = 1, reason = "found" });
        using var down = await PostAsync(owner, "adjust", new { variantId = tracked, location = "goods", direction = "decrease", quantity = 1, reason = "lost" });

        foreach (var response in new[] { up, down })
        {
            response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
            (await CodeAsync(response)).ShouldBe("serial_tracked");
        }
    }

    [Fact]
    public async Task The_transfer_endpoint_refuses_a_serial_variant()
    {
        using var owner = await OwnerClientAsync();
        var (_, tracked, _) = await SeedVariantsAsync();

        using var response = await PostAsync(owner, "transfer", new { variantId = tracked, from = "goods", to = "storage", quantity = 1 });

        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(response)).ShouldBe("serial_tracked");
    }

    [Fact]
    public async Task The_adjust_endpoint_still_works_for_a_plain_variant()
    {
        using var owner = await OwnerClientAsync();
        var (_, _, plain) = await SeedVariantsAsync();

        using var response = await PostAsync(owner, "adjust", new { variantId = plain, location = "goods", direction = "increase", quantity = 2, reason = "found" });

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string action, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri($"/api/v1/stock/{action}", UriKind.Relative))
        {
            Content = JsonContent.Create(body),
        };
        request.Headers.TryAddWithoutValidation("Idempotency-Key", Guid.NewGuid().ToString());

        return await client.SendAsync(request, Token);
    }

    private async Task<T> InTransactionAsync<T>(Func<IStockService, Task<T>> action)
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

    private async Task NothingSavedAsync(int variant, int branch)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        (await context.StockMovements.IgnoreQueryFilters().AnyAsync(item => item.VariantId == variant, Token)).ShouldBeFalse();
        (await context.StockLevels.IgnoreQueryFilters().AnyAsync(item => item.VariantId == variant && item.BranchId == branch, Token)).ShouldBeFalse();
        (await context.StorageLevels.IgnoreQueryFilters().AnyAsync(item => item.VariantId == variant && item.BranchId == branch, Token)).ShouldBeFalse();
    }

    private async Task<(int Branch, int Tracked, int Plain)> SeedVariantsAsync()
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await context.Branches.IgnoreQueryFilters().OrderBy(item => item.Id).FirstOrDefaultAsync(Token);

        if (branch is null)
        {
            branch = new Branch { Name = "Guard branch" };
            context.Branches.Add(branch);
        }

        var tracked = NewProduct("Phone", isSerialTracked: true);
        var plain = NewProduct("Charger", isSerialTracked: false);
        context.Products.AddRange(tracked, plain);
        await context.SaveChangesAsync(Token);

        return (branch.Id, tracked.Variants.Single().Id, plain.Variants.Single().Id);
    }

    private static Product NewProduct(string name, bool isSerialTracked)
    {
        var product = new Product
        {
            Name = name,
            SearchText = name.ToLowerInvariant(),
            IsSerialTracked = isSerialTracked,
        };
        product.Variants.Add(new ProductVariant
        {
            AttributesKey = string.Empty,
            DisplayName = name,
            SearchText = name.ToLowerInvariant(),
            IsDefault = true,
            SalePrice = 100m,
            MinSalePrice = 80m,
        });

        return product;
    }
}
