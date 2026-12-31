using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.Application.Common;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Independent_guest_orders_reserve_once_and_replay(bool allowLockConflictRetry)
    {
        const string orders = "/api/v1/store/orders";
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var (_, option, variant) = await ArrangeCartListingAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await db.Branches.SingleAsync(row => row.IsMain, Token);
        var governorate = await db.Governorates.FirstAsync(row => row.IsActive, Token);
        var company = new ShippingCompany { Name = "Concurrent checkout carrier", NormalizedName = "CONCURRENT CHECKOUT CARRIER" };
        db.ShippingCompanies.Add(company);
        await db.SaveChangesAsync(Token);
        var now = Factory.Clock.UtcNow;
        db.AddRange(
            new WebDeliveryRoute { BranchId = branch.Id, GovernorateId = governorate.Id, CompanyId = company.Id, IsActive = true },
            new ShippingRate
            {
                CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 25m, CreatedById = owner.Id,
                CreatedAtUtc = now, EffectiveFromUtc = now,
            });
        await db.SaveChangesAsync(Token);
        (await StockQuery().ExecuteUpdateAsync(update => update.SetProperty(row => row.Quantity, 4), Token)).ShouldBe(1);
        var reservedBefore = await StockQuery().Select(row => row.ReservedQuantity).SingleAsync(Token);
        var moneyBefore = await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token);

        var clientOptions = new WebApplicationFactoryClientOptions { HandleCookies = false };
        using var first = Factory.CreateClient(clientOptions);
        using var second = Factory.CreateClient(clientOptions);
        var firstQuote = await PrepareAsync(first, "01000000001", "concurrent-guest-first");
        var secondQuote = await PrepareAsync(second, "01000000002", "concurrent-guest-second");
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstTask = SubmitTogetherAsync(first, firstQuote);
        var secondTask = SubmitTogetherAsync(second, secondQuote);
        start.SetResult();
        var responses = await Task.WhenAll(firstTask, secondTask);
        using var firstResponse = responses[0];
        using var secondResponse = responses[1];

        var firstOrder = await CompleteAsync(first, firstQuote, firstResponse);
        var secondOrder = await CompleteAsync(second, secondQuote, secondResponse);
        firstOrder.Id.ShouldNotBe(secondOrder.Id);

        foreach (var (guest, quote, order) in new[] { (first, firstQuote, firstOrder), (second, secondQuote, secondOrder) })
        {
            using var replay = await guest.PostAsJsonAsync(orders, new { quoteId = quote }, Token);
            await ExpectJourneyStatusAsync(replay, HttpStatusCode.Created);
            (await replay.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token)).ShouldNotBeNull().Id.ShouldBe(order.Id);
            var persisted = await db.WebOrders.IgnoreQueryFilters().AsNoTracking()
                .SingleAsync(row => row.BranchId == branch.Id && row.SubmittedQuoteId == quote, Token);
            persisted.PublicId.ShouldBe(order.Id);
            (await db.WebOrderAttempts.IgnoreQueryFilters().CountAsync(row => row.OrderId == persisted.Id, Token)).ShouldBe(1);
        }

        (await db.WebOrders.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
        (await db.WebOrderAttempts.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
        (await db.WebRequestKeys.IgnoreQueryFilters().CountAsync(row => row.Operation == "submit-order", Token)).ShouldBe(2);
        var stock = await StockQuery().SingleAsync(Token);
        stock.Quantity.ShouldBe(4);
        stock.ReservedQuantity.ShouldBe(reservedBefore + 2);
        (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(moneyBefore);

        async Task<Guid> PrepareAsync(HttpClient guest, string phone, string key)
        {
            using var opened = await guest.GetAsync(CartRoute, Token);
            await ExpectJourneyStatusAsync(opened, HttpStatusCode.OK);
            guest.DefaultRequestHeaders.Add("Cookie", opened.Headers.GetValues("Set-Cookie")
                .Single(value => value.StartsWith("elmahata_store_guest=", StringComparison.Ordinal)).Split(';')[0]);
            guest.DefaultRequestHeaders.Add("X-Client-Type", "web");
            using var added = await guest.PutAsJsonAsync(CartRoute + $"/items/{option}", new { quantity = 1 }, Token);
            await ExpectJourneyStatusAsync(added, HttpStatusCode.OK);
            var cart = (await added.Content.ReadFromJsonAsync<WebCartDetails>(Token)).ShouldNotBeNull();
            var address = new
            {
                recipientName = "Concurrent guest", phone, whatsApp = phone,
                governorateId = governorate.Id, city = "City", address = "Street",
            };
            using var response = await guest.PostAsJsonAsync("/api/v1/store/checkout/quote", new { cartVersion = cart.Version, address }, Token);
            await ExpectJourneyStatusAsync(response, HttpStatusCode.OK);
            guest.DefaultRequestHeaders.Add("Idempotency-Key", key);
            return (await response.Content.ReadFromJsonAsync<WebCheckoutDetails>(Token)).ShouldNotBeNull().Id;
        }

        async Task<HttpResponseMessage> SubmitTogetherAsync(HttpClient guest, Guid quote)
        {
            await start.Task.WaitAsync(Token);
            return await guest.PostAsJsonAsync(orders, new { quoteId = quote }, Token);
        }

        async Task<WebOrderDetails> CompleteAsync(HttpClient guest, Guid quote, HttpResponseMessage response)
        {
            if (allowLockConflictRetry && response.StatusCode == HttpStatusCode.Conflict)
            {
                using var body = await response.Content.ReadFromJsonAsync<JsonDocument>(Token);
                body.ShouldNotBeNull().RootElement.GetProperty("code").GetString().ShouldBe(ErrorCodes.LockConflict);
                using var retry = await guest.PostAsJsonAsync(orders, new { quoteId = quote }, Token);
                await ExpectJourneyStatusAsync(retry, HttpStatusCode.Created);
                return (await retry.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token)).ShouldNotBeNull();
            }

            await ExpectJourneyStatusAsync(response, HttpStatusCode.Created);
            return (await response.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token)).ShouldNotBeNull();
        }

        IQueryable<Elmahata.Domain.Inventory.StockLevel> StockQuery() => db.StockLevels.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.BranchId == branch.Id && row.VariantId == variant);
    }
}
