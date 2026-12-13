using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Common;
using Elmahata.Application.Promotions;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class CouponLifecycleTests(ApiFactory factory) : CatalogTestBase(factory)
{
    private const string Route = "/api/v1/coupons";

    [Fact]
    public async Task Replaying_random_distribution_returns_the_original_recipients_and_does_not_draw_again()
    {
        using var owner = await OwnerClientAsync();
        var accounts = await AccountsAsync();
        var coupon = await PublishAsync(owner, " random-١ ", assigned: true, limit: 2);
        var request = new { ExpectedVersionNo = 1, RequestKey = "draw-one", SelectionMode = "Random", Count = 1 };
        var first = await WriteAsync(owner, $"{Route}/{coupon.Id}/distributions", request, "draw-request-one", HttpStatusCode.OK);
        var replay = await WriteAsync(owner, $"{Route}/{coupon.Id}/distributions", request, "draw-request-two", HttpStatusCode.OK);
        replay.GetProperty("id").GetInt64().ShouldBe(first.GetProperty("id").GetInt64());
        int winner = first.GetProperty("accountIds")[0].GetInt32();
        accounts.Select(account => account.Id).ShouldContain(winner);
        replay.GetProperty("accountIds")[0].GetInt32().ShouldBe(winner);
        int other = accounts.Single(account => account.Id != winner).Id;
        await WriteAsync(owner, $"{Route}/{coupon.Id}/distributions", new
        {
            ExpectedVersionNo = 1, RequestKey = "explicit-two", SelectionMode = "Explicit", AccountIds = new[] { other },
        }, "draw-request-three", HttpStatusCode.OK);
        await WriteAsync(owner, $"{Route}/{coupon.Id}/distributions", new
        {
            ExpectedVersionNo = 1, RequestKey = "draw-one", SelectionMode = "Random", Count = 2,
        }, "draw-changed", HttpStatusCode.Conflict);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.CouponDistributions.CountAsync(Token)).ShouldBe(2);
        (await db.CouponRecipients.CountAsync(Token)).ShouldBe(2);
        (await db.Coupons.SingleAsync(Token)).NormalizedCode.ShouldBe("RANDOM-1");
    }

    [Fact]
    public async Task One_seat_survives_partial_corrections_and_is_reserved_for_the_restored_account()
    {
        using var owner = await OwnerClientAsync();
        var accounts = await AccountsAsync();
        var coupon = await PublishAsync(owner, "last-seat", assigned: false, limit: 1);
        var first = await DraftAsync(accounts[0], coupon.VersionId);
        var second = await DraftAsync(accounts[1], coupon.VersionId);
        var outcomes = await Task.WhenAll(ReserveAsync(first), ReserveAsync(second));
        outcomes.Count(result => result.IsSuccess).ShouldBe(1);
        var hold = outcomes.Single(result => result.IsSuccess).Value;
        var winner = accounts.Single(account => account.Id == hold.AccountId);
        var loser = accounts.Single(account => account.Id != hold.AccountId);
        (await ReserveAsync(first.AccountId == hold.AccountId ? first : second)).Value.ShouldBe(hold);

        (await WriteInTransactionAsync(service => service.ConfirmAsync(hold, Token))).IsSuccess.ShouldBeTrue();
        var partial = new CouponCorrection("partial", Cancelled: false, HasReplacement: false, new Dictionary<int, int> { [1] = 1 });
        (await WriteInTransactionAsync(service => service.CorrectAsync(hold, partial, Token))).IsSuccess.ShouldBeTrue();
        (await QuoteAsync(winner.Id)).IsFailure.ShouldBeTrue();
        (await QuoteAsync(loser.Id)).IsFailure.ShouldBeTrue();
        var full = new CouponCorrection("full", Cancelled: false, HasReplacement: false, new Dictionary<int, int> { [1] = 2 });
        (await WriteInTransactionAsync(service => service.CorrectAsync(hold, full, Token))).IsSuccess.ShouldBeTrue();
        (await WriteInTransactionAsync(service => service.CorrectAsync(hold, full, Token))).IsSuccess.ShouldBeTrue();
        (await QuoteAsync(loser.Id)).IsFailure.ShouldBeTrue();
        (await QuoteAsync(winner.Id)).Value.Pricing.Discount.ShouldBe(20m);

        var secondAttempt = await DraftAsync(winner, coupon.VersionId);
        var reused = (await ReserveAsync(secondAttempt)).Value;
        Factory.Clock.Advance(TimeSpan.FromMinutes(6));
        (await WriteInTransactionAsync(service => service.ConfirmAsync(reused, Token))).IsFailure.ShouldBeTrue();
        (await QuoteAsync(loser.Id)).IsFailure.ShouldBeTrue();
        (await QuoteAsync(winner.Id)).IsSuccess.ShouldBeTrue();
        (await WriteInTransactionAsync(service => service.ReleaseAsync(reused, Token))).IsSuccess.ShouldBeTrue();
        (await QuoteAsync(winner.Id)).IsSuccess.ShouldBeTrue();
        Factory.Clock.Advance(TimeSpan.FromMinutes(5));
        (await QuoteAsync(winner.Id)).IsFailure.ShouldBeTrue();

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.BenefitEvents.IgnoreQueryFilters().CountAsync(row => row.CorrectionKey == "full", Token)).ShouldBe(1);
        (await db.DiscountAllocations.IgnoreQueryFilters().CountAsync(row => row.BenefitUseId == hold.UseId, Token)).ShouldBe(1);
        (await db.BenefitUses.IgnoreQueryFilters().SingleAsync(row => row.Id == reused.UseId, Token)).ReusedFromId.ShouldBe((long?)hold.UseId);
    }

    private async Task<(long Id, long VersionId)> PublishAsync(HttpClient owner, string code, bool assigned, int limit)
    {
        var now = Factory.Clock.UtcNow;
        var body = await WriteAsync(owner, Route, new
        {
            Code = code,
            Terms = new
            {
                StartsAtUtc = now.AddMinutes(-1), EndsAtUtc = now.AddMinutes(10), Mode = "Amount", Value = 20m,
                MaxUsers = limit, Audience = assigned ? "Assigned" : "AllAccounts",
            },
        }, "create", HttpStatusCode.Created);
        long id = body.GetProperty("id").GetInt64();
        await WriteAsync(owner, $"{Route}/{id}/publish", new { ExpectedVersionNo = 1 }, "publish", HttpStatusCode.OK);
        return (id, body.GetProperty("versionId").GetInt64());
    }

    private static async Task<JsonElement> WriteAsync(HttpClient owner, string path, object body, string key, HttpStatusCode status)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        using var response = await owner.SendAsync(request, Token);
        response.StatusCode.ShouldBe(status, await response.Content.ReadAsStringAsync(Token));
        return await BodyAsync(response);
    }

    private async Task<CustomerAccount[]> AccountsAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var first = new Customer { FullName = "Coupon one", SearchName = "coupon one", Phone = "01012345678", NormalizedPhone = "+201012345678" };
        var second = new Customer { FullName = "Coupon two", SearchName = "coupon two", Phone = "01012345679", NormalizedPhone = "+201012345679" };
        db.Customers.AddRange(first, second);
        await db.SaveChangesAsync(Token);
        CustomerAccount[] accounts =
        [
            new() { CustomerId = first.Id, Email = "coupon-one@example.test" },
            new() { CustomerId = second.Id, Email = "coupon-two@example.test" },
        ];
        db.CustomerAccounts.AddRange(accounts);
        await db.SaveChangesAsync(Token);
        return accounts;
    }

    private async Task<ReserveCouponRequest> DraftAsync(CustomerAccount account, long versionId)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var variant = new ProductVariant
        {
            Product = new Product { Name = "Coupon product", SearchText = "coupon product" },
            DisplayName = "Coupon item", SalePrice = 100m, MinSalePrice = 50m,
        };
        db.ProductVariants.Add(variant);
        await db.SaveChangesAsync(Token);
        int branch = await db.Branches.Where(row => row.IsMain).Select(row => row.Id).SingleAsync(Token);
        var now = Factory.Clock.UtcNow;
        var key = Guid.NewGuid();
        var document = new PriceDocument
        {
            BranchId = branch, Channel = PromotionChannel.Web, AccountId = account.Id, CustomerId = account.CustomerId,
            WebOrderKey = key, PricedAtUtc = now, QuoteFingerprint = new string('A', 64), GoodsGross = 200m, GoodsNet = 180m, Total = 180m,
        };
        db.PriceLines.Add(new PriceLine
        {
            Document = document, LineNo = 1, VariantId = variant.Id, Quantity = 2, BaseUnitPrice = 100m,
            ChargedUnitPrice = 100m, MinUnitPriceSnapshot = 50m, NetAmount = 180m,
        });
        await db.SaveChangesAsync(Token);
        return new(document.Id, account.Id, key, versionId, now.AddMinutes(5));
    }

    private async Task<Result<CouponHoldKey>> ReserveAsync(ReserveCouponRequest request)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Token);
        var result = await scope.ServiceProvider.GetRequiredService<CouponLifecycle>().ReserveAsync(request, Token);
        if (result.IsSuccess) await transaction.CommitAsync(Token);
        return result;
    }

    private async Task<Result> WriteInTransactionAsync(Func<CouponLifecycle, Task<Result>> action)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(Token);
        var result = await action(scope.ServiceProvider.GetRequiredService<CouponLifecycle>());
        if (result.IsSuccess) await transaction.CommitAsync(Token);
        return result;
    }

    private async Task<Result<CouponQuote>> QuoteAsync(int accountId)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<CouponLifecycle>()
            .QuoteAsync("last-seat", accountId, [new(1, 2, 100m, 100m, 50m)], Token);
    }
}
