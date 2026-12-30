using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Elmahata.API.Services;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Confirmation_and_expiry_preserve_the_other_order_reservation(bool expireBeforeConfirmation)
    {
        await SeedAsync();
        var owner = await ReadyOwnerAsync();
        var (_, option, variant) = await ArrangeCartListingAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await db.Branches.SingleAsync(row => row.IsMain, Token);
        var governorate = await db.Governorates.FirstAsync(row => row.IsActive, Token);
        var company = new ShippingCompany { Name = "Deadline carrier", NormalizedName = "DEADLINE CARRIER" };
        db.ShippingCompanies.Add(company);
        await db.SaveChangesAsync(Token);
        var now = Factory.Clock.UtcNow;
        db.AddRange(new ShippingRate
        {
            CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 25m,
            CreatedById = owner.Id, CreatedAtUtc = now, EffectiveFromUtc = now,
        }, new WebDeliveryRoute
        {
            BranchId = branch.Id, CompanyId = company.Id, GovernorateId = governorate.Id, IsActive = true,
        });
        await db.SaveChangesAsync(Token);

        var stock = db.StockLevels.IgnoreQueryFilters().AsNoTracking().Where(row => row.BranchId == branch.Id && row.VariantId == variant);
        (await stock.ExecuteUpdateAsync(set => set.SetProperty(row => row.Quantity, 2).SetProperty(row => row.ReservedQuantity, 0), Token))
            .ShouldBe(1);
        using var guest = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var opened = await guest.GetAsync(CartRoute, Token);
        await ExpectJourneyStatusAsync(opened, HttpStatusCode.OK);
        guest.DefaultRequestHeaders.Add("Cookie", opened.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith("elmahata_store_guest=", StringComparison.Ordinal)).Split(';')[0]);
        guest.DefaultRequestHeaders.Add("X-Client-Type", "web");

        var address = new { recipientName = "Deadline fixture", phone = "01012345678", whatsApp = "01012345678",
            governorateId = governorate.Id, city = "Test city", address = "Test street" };
        var target = await SubmitAsync("deadline-target");
        Factory.Clock.Advance(TimeSpan.FromHours(12));
        var future = await SubmitAsync("deadline-future");
        if (expireBeforeConfirmation) AdvancePastTargetDeadline();
        (await stock.SingleAsync(Token)).ReservedQuantity.ShouldBe(2);

        var orders = db.WebOrders.IgnoreQueryFilters().AsNoTracking().Where(row => row.BranchId == branch.Id);
        long targetId = await orders.Where(row => row.PublicId == target.Id).Select(row => row.Id).SingleAsync(Token);
        long futureId = await orders.Where(row => row.PublicId == future.Id).Select(row => row.Id).SingleAsync(Token);
        var attempts = db.WebOrderAttempts.IgnoreQueryFilters().AsNoTracking().Where(row => row.BranchId == branch.Id);
        long document = await attempts.Where(row => row.OrderId == targetId).Select(row => row.PriceDocumentId).SingleAsync(Token);
        long futureDocument = await attempts.Where(row => row.OrderId == futureId).Select(row => row.PriceDocumentId).SingleAsync(Token);

        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        var scopes = Factory.Services.GetRequiredService<IServiceScopeFactory>();
        using var worker = new WebOrderExpiryWorker(scopes, NullLogger<WebOrderExpiryWorker>.Instance);
        var start = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var confirmation = ConfirmAsync();
        var expiry = RunExpiryAsync();
        start.SetResult();
        await Task.WhenAll(confirmation, expiry);
        using var response = await confirmation;

        var expectedStatus = expireBeforeConfirmation ? WebOrderStatus.Expired : WebOrderStatus.Fulfilled;
        var expectedBenefit = expireBeforeConfirmation ? WebBenefitStatus.Expired : WebBenefitStatus.Confirmed;
        int shipmentCount = expireBeforeConfirmation ? 0 : 1;
        if (expireBeforeConfirmation)
        {
            await ExpectJourneyStatusAsync(response, HttpStatusCode.Conflict);
            (await response.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString()
                .ShouldBe("web_order_state_conflict");
        }
        else
        {
            await ExpectJourneyStatusAsync(response, HttpStatusCode.OK);
            (await response.Content.ReadFromJsonAsync<WebFulfillmentResult>(OrderJson, Token)).ShouldNotBeNull()
                .Status.ShouldBe(WebOrderStatus.Fulfilled);
            AdvancePastTargetDeadline();
        }

        // Simulate an earlier scan passing the same candidate to a restarted worker.
        await using (var retry = scopes.CreateAsyncScope())
        {
            var bound = await retry.ServiceProvider.GetRequiredService<WebStoreIdentity>().BindWorkerAsync(branch.Id, Token);
            bound.IsSuccess.ShouldBeTrue();
            var lifecycle = retry.ServiceProvider.GetRequiredService<WebOrderLifecycle>();
            (await lifecycle.ExpireAsync(new WebOrderExpiry(branch.Id, targetId), Token)).IsSuccess.ShouldBeTrue();
        }
        using var restarted = new WebOrderExpiryWorker(scopes, NullLogger<WebOrderExpiryWorker>.Instance);
        await restarted.RunCycleAsync(Token);

        (await orders.SingleAsync(row => row.Id == targetId, Token)).Status.ShouldBe(expectedStatus);
        (await orders.SingleAsync(row => row.Id == futureId, Token)).Status.ShouldBe(WebOrderStatus.PendingReview);
        var benefits = db.WebBenefitReservations.IgnoreQueryFilters().AsNoTracking();
        (await benefits.SingleAsync(row => row.PriceDocumentId == document, Token)).Status.ShouldBe(expectedBenefit);
        (await benefits.SingleAsync(row => row.PriceDocumentId == futureDocument, Token)).Status.ShouldBe(WebBenefitStatus.Pending);
        var remaining = await stock.SingleAsync(Token);
        remaining.Quantity.ShouldBe(2 - shipmentCount);
        remaining.ReservedQuantity.ShouldBe(1);

        var transitions = await db.WebOrderEvents.IgnoreQueryFilters().Where(row => row.OrderId == targetId &&
                (row.ToStatus == WebOrderStatus.Expired || row.ToStatus == WebOrderStatus.Fulfilled))
            .Select(row => row.ToStatus).ToArrayAsync(Token);
        transitions.ShouldBe(new[] { expectedStatus });
        (await db.WebFulfillments.IgnoreQueryFilters().CountAsync(row => row.OrderId == targetId, Token)).ShouldBe(shipmentCount);
        (await db.ShippingOrders.IgnoreQueryFilters().CountAsync(row => row.BranchId == branch.Id, Token)).ShouldBe(shipmentCount);
        (await db.StockMovements.IgnoreQueryFilters().CountAsync(row => row.SourceType == DocumentType.WebOrder && row.SourceId == targetId, Token))
            .ShouldBe(shipmentCount);

        async Task<WebOrderDetails> SubmitAsync(string key)
        {
            using var added = await guest.PutAsJsonAsync(CartRoute + $"/items/{option}", new { quantity = 1 }, Token);
            await ExpectJourneyStatusAsync(added, HttpStatusCode.OK);
            var cart = (await added.Content.ReadFromJsonAsync<WebCartDetails>(Token)).ShouldNotBeNull();
            using var quoted = await guest.PostAsJsonAsync("/api/v1/store/checkout/quote", new { cartVersion = cart.Version, address }, Token);
            await ExpectJourneyStatusAsync(quoted, HttpStatusCode.OK);
            var quote = (await quoted.Content.ReadFromJsonAsync<WebCheckoutDetails>(Token)).ShouldNotBeNull();
            using var created = await PostJourneyAsync(guest, "/api/v1/store/orders", key, new { quoteId = quote.Id });
            await ExpectJourneyStatusAsync(created, HttpStatusCode.Created);
            return (await created.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token)).ShouldNotBeNull();
        }

        void AdvancePastTargetDeadline()
        {
            Factory.Clock.Advance(target.ExpiresAtUtc - Factory.Clock.UtcNow + TimeSpan.FromMinutes(1));
            future.ExpiresAtUtc.ShouldBeGreaterThan(Factory.Clock.UtcNow);
        }

        async Task<HttpResponseMessage> ConfirmAsync()
        {
            await start.Task.WaitAsync(Token);
            return await PostJourneyAsync(admin, $"/api/v1/web-admin/orders/{targetId}/confirm", "deadline-confirm", new { });
        }

        async Task RunExpiryAsync()
        {
            await start.Task.WaitAsync(Token);
            await worker.RunCycleAsync(Token);
        }
    }
}
