using System.Net;
using System.Net.Http.Json;
using Elmahata.API.Services;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    [Fact]
    public async Task Expiry_worker_drains_multiple_batches_and_defers_blocked_orders()
    {
        const int overdue = 105;
        const int units = overdue + 1;
        const string quoteRoute = "/api/v1/store/checkout/quote";
        const string orders = "/api/v1/store/orders";
        await using var fixtureScope = CreateScope();
        var db = fixtureScope.ServiceProvider.GetRequiredService<AppDbContext>();

        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var (_, option, stockVariant) = await ArrangeCartListingAsync();
        var branch = await db.Branches.SingleAsync(row => row.IsMain, Token);
        var governorate = await db.Governorates.FirstAsync(row => row.IsActive, Token);
        var company = new ShippingCompany { Name = "Expiry cycle carrier", NormalizedName = "EXPIRY CYCLE CARRIER" };
        db.ShippingCompanies.Add(company);
        await db.SaveChangesAsync(Token);
        var now = Factory.Clock.UtcNow;
        db.ShippingRates.Add(new ShippingRate
        {
            CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 25m, CreatedById = owner.Id,
            CreatedAtUtc = now, EffectiveFromUtc = now,
        });
        db.WebDeliveryRoutes.Add(new WebDeliveryRoute
        {
            BranchId = branch.Id, CompanyId = company.Id, GovernorateId = governorate.Id, IsActive = true,
        });
        await db.SaveChangesAsync(Token);

        var stock = db.StockLevels.IgnoreQueryFilters().Where(row => row.BranchId == branch.Id && row.VariantId == stockVariant);
        // Replace the generic catalog fixture's placeholder reservation with stock for these orders.
        (await stock.ExecuteUpdateAsync(set => set
            .SetProperty(row => row.Quantity, units)
            .SetProperty(row => row.ReservedQuantity, 0), Token)).ShouldBe(1);
        var address = new
        {
            recipientName = "Expiry fixture", phone = "01012345678", whatsApp = "01012345678",
            governorateId = governorate.Id, city = "Test city", address = "Test street",
        };
        using var guest = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var opened = await guest.GetAsync(CartRoute, Token);
        opened.StatusCode.ShouldBe(HttpStatusCode.OK);
        guest.DefaultRequestHeaders.Add("Cookie", opened.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith("elmahata_store_guest=", StringComparison.Ordinal)).Split(';')[0]);
        guest.DefaultRequestHeaders.Add("X-Client-Type", "web");
        for (int index = 1; index <= overdue; index++) await SubmitAsync(index);
        Factory.Clock.Advance(TimeSpan.FromHours(12));
        Guid future = await SubmitAsync(units);
        Factory.Clock.Advance(TimeSpan.FromHours(12) + TimeSpan.FromMinutes(2));

        var allOrders = db.WebOrders.IgnoreQueryFilters().AsNoTracking().Where(row => row.BranchId == branch.Id);
        var blocked = await AddBlockedOrderAsync(await allOrders.Select(row => row.CustomerId).FirstAsync(Token));
        (await stock.Select(row => row.ReservedQuantity).SingleAsync(Token)).ShouldBe(units);
        int originalMoneyTransactions = await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token);
        var serviceScopes = Factory.Services.GetRequiredService<IServiceScopeFactory>();
        var logger = new ExpiryWarningCounter();
        using (var worker = new WebOrderExpiryWorker(serviceScopes, logger))
            await worker.RunCycleAsync(Token);

        await AssertExpiredAsync();
        logger.Count.ShouldBe(1);

        // A later cycle can retry the blocked order and must not release stock again.
        using (var restarted = new WebOrderExpiryWorker(serviceScopes, logger))
            await restarted.RunCycleAsync(Token);

        await AssertExpiredAsync();
        logger.Count.ShouldBe(2);

        async Task AssertExpiredAsync()
        {
            (await allOrders.CountAsync(row => row.Status == WebOrderStatus.Expired, Token)).ShouldBe(overdue);
            (await allOrders.SingleAsync(row => row.PublicId == future, Token)).Status.ShouldBe(WebOrderStatus.PendingReview);
            (await db.WebOrders.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == blocked.Id, Token))
                .Status.ShouldBe(WebOrderStatus.PendingReview);
            var level = await stock.AsNoTracking().SingleAsync(Token);
            level.Quantity.ShouldBe(units);
            level.ReservedQuantity.ShouldBe(1);
            var events = await db.WebOrderEvents.IgnoreQueryFilters().Where(row => row.BranchId == branch.Id &&
                    row.Kind == nameof(WebOrderStatus.Expired) && row.ToStatus == WebOrderStatus.Expired)
                .Select(row => row.OrderId).ToListAsync(Token);
            events.Count.ShouldBe(overdue);
            events.Distinct().Count().ShouldBe(overdue);
            (await db.WebOrderAttempts.IgnoreQueryFilters().CountAsync(row => row.BranchId == branch.Id && row.IsCurrent, Token))
                .ShouldBe(1);
            (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(originalMoneyTransactions);
        }

        async Task<WebOrder> AddBlockedOrderAsync(int customerId)
        {
            int unavailable = await AddBranchAsync();
            var guestSession = new WebGuestSession
            {
                BranchId = unavailable,
                SessionHash = new string('a', 64),
                ExpiresAtUtc = Factory.Clock.UtcNow.AddDays(1),
            };
            db.WebGuestSessions.Add(guestSession);
            await db.SaveChangesAsync(Token);
            var submitted = Factory.Clock.UtcNow.AddHours(-3);
            var order = new WebOrder
            {
                BranchId = unavailable,
                PublicId = Guid.NewGuid(),
                Number = "W-EXPIRY-BLOCKED",
                CustomerId = customerId,
                GuestSessionId = guestSession.Id,
                SubmitPrincipalKind = WebPrincipalKind.Guest,
                SubmitPrincipalKey = guestSession.Id,
                SubmitKey = "expiry-blocked",
                SubmittedQuoteId = Guid.NewGuid(),
                Status = WebOrderStatus.PendingReview,
                SubmittedAtUtc = submitted,
                HoldMinutesSnapshot = 60,
                ExpiresAtUtc = submitted.AddHours(1),
            };
            db.WebOrders.Add(order);
            await db.SaveChangesAsync(Token);
            return order;
        }

        async Task<Guid> SubmitAsync(int number)
        {
            using var added = await guest.PutAsJsonAsync(CartRoute + $"/items/{option}", new { quantity = 1 }, Token);
            added.StatusCode.ShouldBe(HttpStatusCode.OK, $"Fixture order {number}: {await added.Content.ReadAsStringAsync(Token)}");
            var cart = (await added.Content.ReadFromJsonAsync<WebCartDetails>(Token)).ShouldNotBeNull();
            using var quoted = await guest.PostAsJsonAsync(quoteRoute, new { cartVersion = cart.Version, address }, Token);
            quoted.StatusCode.ShouldBe(HttpStatusCode.OK, await quoted.Content.ReadAsStringAsync(Token));
            var quote = (await quoted.Content.ReadFromJsonAsync<WebCheckoutDetails>(Token)).ShouldNotBeNull();
            using var request = new HttpRequestMessage(HttpMethod.Post, orders);
            request.Headers.Add("Idempotency-Key", $"expiry-cycle-{number}");
            request.Content = JsonContent.Create(new { quoteId = quote.Id });
            using var created = await guest.SendAsync(request, Token);
            created.StatusCode.ShouldBe(HttpStatusCode.Created, await created.Content.ReadAsStringAsync(Token));
            var order = (await created.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token)).ShouldNotBeNull();
            order.Status.ShouldBe(WebOrderStatus.PendingReview);
            return order.Id;
        }
    }

    private sealed class ExpiryWarningCounter : ILogger<WebOrderExpiryWorker>
    {
        public int Count { get; private set; }

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel == LogLevel.Warning;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel)) Count++;
        }
    }
}
