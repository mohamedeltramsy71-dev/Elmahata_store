using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Elmahata.Application.WebStore;
using Elmahata.API.Services;
using Microsoft.Extensions.Logging.Abstractions;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Application.Shipping;
using Elmahata.Application.Sales;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Elmahata.Domain.WebStore;
using Elmahata.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

public sealed partial class WebCatalogPublishingTests
{
    private static readonly JsonSerializerOptions OrderJson = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    [Fact]
    public async Task Checkout_quote_uses_server_rate_and_rejects_foreign_and_stale_quotes()
    {
        await SeedAsync();
        var staff = await ReadyOwnerAsync();
        var (_, variant, stockVariant) = await ArrangeCartListingAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await db.Branches.SingleAsync(row => row.IsMain, Token);
        var governorate = await db.Governorates.FirstAsync(row => row.IsActive, Token);
        var company = new ShippingCompany { Name = "Checkout carrier", NormalizedName = "CHECKOUT CARRIER" };
        db.ShippingCompanies.Add(company);
        await db.SaveChangesAsync(Token);
        var now = Factory.Clock.UtcNow;
        var rate = new ShippingRate
        {
            CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 25m, CreatedById = staff.Id,
            CreatedAtUtc = now, EffectiveFromUtc = now,
        };
        db.ShippingRates.Add(rate);
        await db.SaveChangesAsync(Token);
        using var guest = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var opened = await guest.GetAsync(CartRoute, Token);
        guest.DefaultRequestHeaders.Add("Cookie", opened.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith("elmahata_store_guest=")).Split(';')[0]);
        guest.DefaultRequestHeaders.Add("X-Client-Type", "web");
        using var added = await guest.PutAsJsonAsync(CartRoute + $"/items/{variant}", new { quantity = 1 }, Token);
        added.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cart = (await added.Content.ReadFromJsonAsync<WebCartDetails>(Token))!;
        const string route = "/api/v1/store/checkout/quote";
        var address = new { recipientName = "Recipient", phone = "01012345678", whatsApp = "01012345678",
            governorateId = governorate.Id, city = "City", address = "Street" };
        using var noRoute = await guest.PostAsJsonAsync(route, new { cartVersion = cart.Version, address }, Token);
        noRoute.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        db.WebDeliveryRoutes.Add(new WebDeliveryRoute
        {
            BranchId = branch.Id, GovernorateId = governorate.Id, CompanyId = company.Id, IsActive = true,
        });
        await db.SaveChangesAsync(Token);
        using var denied = await guest.PostAsJsonAsync(route, new { cartVersion = cart.Version, address, couponCode = "guest" }, Token);
        denied.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        using var response = await guest.PostAsJsonAsync(route, new { cartVersion = cart.Version, address }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var quote = (await response.Content.ReadFromJsonAsync<WebCheckoutDetails>(Token))!;
        quote.Shipping.RateId.ShouldBe(rate.Id);
        quote.Shipping.Fee.ShouldBe(25m);
        quote.Total.ShouldBe(45m);
        var validation = route + $"/{quote.Id}/validate";
        using var valid = await guest.PostAsync(validation, null, Token);
        valid.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var other = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var otherSession = await other.GetAsync(CartRoute, Token);
        other.DefaultRequestHeaders.Add("Cookie", otherSession.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith("elmahata_store_guest=")).Split(';')[0]);
        other.DefaultRequestHeaders.Add("X-Client-Type", "web");
        using var foreign = await other.PostAsync(validation, null, Token);
        foreign.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        rate.EffectiveToUtc = Factory.Clock.UtcNow;
        await db.SaveChangesAsync(Token);
        db.ShippingRates.Add(new ShippingRate
        {
            CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 35m, CreatedById = staff.Id,
            CreatedAtUtc = Factory.Clock.UtcNow, EffectiveFromUtc = Factory.Clock.UtcNow,
        });
        await db.SaveChangesAsync(Token);
        using var stale = await guest.PostAsync(validation, null, Token);
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var stock = await db.StockLevels.IgnoreQueryFilters().SingleAsync(row => row.VariantId == stockVariant, Token);
        stock.ReservedQuantity.ShouldBe(1);
        using var removal = await guest.DeleteAsync(CartRoute + $"/items/{variant}", Token);
        removal.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var staleCart = await guest.PostAsJsonAsync(route, new { cartVersion = cart.Version, address }, Token);
        staleCart.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var restored = await guest.PutAsJsonAsync(CartRoute + $"/items/{variant}", new { quantity = 1 }, Token);
        restored.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updatedCart = (await restored.Content.ReadFromJsonAsync<WebCartDetails>(Token))!;
        using var refreshed = await guest.PostAsJsonAsync(route, new { cartVersion = updatedCart.Version, address }, Token);
        refreshed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var accepted = (await refreshed.Content.ReadFromJsonAsync<WebCheckoutDetails>(Token))!;
        const string orders = "/api/v1/store/orders";
        var reservedBeforeForeignSubmit = await db.StockLevels.IgnoreQueryFilters().AsNoTracking()
            .Where(row => row.VariantId == stockVariant).Select(row => row.ReservedQuantity).SingleAsync(Token);
        other.DefaultRequestHeaders.Add("Idempotency-Key", "integration-submit");
        using var foreignSubmit = await other.PostAsJsonAsync(orders, new { quoteId = accepted.Id }, Token);
        foreignSubmit.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        other.DefaultRequestHeaders.Remove("Idempotency-Key");
        (await db.WebOrders.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(0);
        (await db.WebOrderAttempts.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(0);
        (await db.StockLevels.IgnoreQueryFilters().AsNoTracking().Where(row => row.VariantId == stockVariant)
            .Select(row => row.ReservedQuantity).SingleAsync(Token)).ShouldBe(reservedBeforeForeignSubmit);
        guest.DefaultRequestHeaders.Add("Idempotency-Key", "integration-submit");
        var submissions = await Task.WhenAll(
            guest.PostAsJsonAsync(orders, new { quoteId = accepted.Id }, Token),
            guest.PostAsJsonAsync(orders, new { quoteId = accepted.Id }, Token));
        using var first = submissions[0];
        using var second = submissions[1];
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        var order = (await first.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token))!;
        (await second.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token))!.Id.ShouldBe(order.Id);
        order.Number.ShouldStartWith("W");
        order.Status.ShouldBe(WebOrderStatus.PendingReview);
        order.Shipping.Fee.ShouldBe(35m);
        order.Total.ShouldBe(55m);
        order.ExpiresAtUtc.ShouldBe(order.SubmittedAtUtc.AddHours(24));
        (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{order.Id}", OrderJson, Token))!.Id.ShouldBe(order.Id);
        using var foreignOrder = await other.GetAsync(orders + $"/{order.Id}", Token);
        foreignOrder.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var changedKey = await guest.PostAsJsonAsync(orders, new { quoteId = quote.Id }, Token);
        changedKey.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        guest.DefaultRequestHeaders.Remove("Idempotency-Key");
        guest.DefaultRequestHeaders.Add("Idempotency-Key", "different-submit");
        using var acceptedQuote = await guest.PostAsJsonAsync(orders, new { quoteId = accepted.Id }, Token);
        acceptedQuote.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var held = await db.StockLevels.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(row => row.VariantId == stockVariant, Token);
        held.ReservedQuantity.ShouldBe(2);
        (await db.WebOrders.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await db.WebOrderAttempts.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        var walletMethod = new PaymentMethod { Name = "Proof wallet", Kind = PaymentMethodKind.Wallet };
        db.PaymentMethods.Add(walletMethod);
        await db.SaveChangesAsync(Token);
        var wallet = new MoneyAccount
        {
            BranchId = branch.Id, Kind = AccountKind.Wallet, Name = "Proof destination",
            WalletKey = "01234567890", PaymentMethodId = walletMethod.Id,
        };
        db.MoneyAccounts.Add(wallet);
        await db.SaveChangesAsync(Token);
        var transactionsBefore = await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token);
        var proofRoute = orders + $"/{order.Id}/payment-proofs";
        var wallets = await guest.GetFromJsonAsync<WebProofWallet[]>(orders + $"/{order.Id}/payment-wallets", Token);
        wallets!.Single(item => item.Id == wallet.Id).Destination.ShouldBe(wallet.WalletKey);
        async Task<HttpResponseMessage> UploadProofAsync(string key, string reference = "Transfer-001", decimal amount = 35m, HttpClient? sender = null)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, proofRoute);
            request.Headers.Add("Idempotency-Key", key);
            using var form = new MultipartFormDataContent();
            form.Add(new StringContent(wallet.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)), "walletId");
            form.Add(new StringContent(amount.ToString(System.Globalization.CultureInfo.InvariantCulture)), "amount");
            form.Add(new StringContent(reference), "transferReference");
            form.Add(new ByteArrayContent(Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAIHRFWHRDb21tZW50AFBSSVZBVEVfRklYVFVSRV9NRVRBREFUQe5VLHsAAABPSURBVHgBAUQAu/8AEECA/xBAgP8QQID/EECA/wAQQID/EECA/xBAgP8QQID/ABBAgP8QQID/EECA/xBAgP8AEECA/xBAgP8QQID/EECA/7/pHPErAqBJAAAAAElFTkSuQmCC")), "file", "receipt.png");
            request.Content = form;
            return await (sender ?? guest).SendAsync(request, Token);
        }

        using var foreignWallets = await other.GetAsync(orders + $"/{order.Id}/payment-wallets", Token);
        foreignWallets.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var mediaBeforeForeignProof = await db.WebMedia.IgnoreQueryFilters().CountAsync(Token);
        using var foreignUpload = await UploadProofAsync("foreign-proof", sender: other);
        foreignUpload.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await db.WebPaymentProofs.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(0);
        (await db.WebMedia.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(mediaBeforeForeignProof);
        (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(transactionsBefore);

        // The proof endpoint accepts a separate action key from order submission.
        guest.DefaultRequestHeaders.Remove("Idempotency-Key");
        using var proofResponse = await UploadProofAsync("proof-first");
        proofResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var proof = (await proofResponse.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!;
        proof.Status.ShouldBe(WebPaymentProofStatus.Pending);
        using var duplicateProof = await UploadProofAsync("proof-first");
        duplicateProof.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await duplicateProof.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!.Id.ShouldBe(proof.Id);
        using var foreignProof = await other.GetAsync(proofRoute, Token);
        foreignProof.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var imageRoute = $"/api/v1/web-admin/proofs/{proof.Id}/image";
        using var anonymousImage = await guest.GetAsync(imageRoute, Token);
        anonymousImage.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var reviewer = Factory.CreateClient();
        await UseTokenAsync(reviewer, staff);
        using var reviewedImage = await reviewer.GetAsync(imageRoute, Token);
        reviewedImage.StatusCode.ShouldBe(HttpStatusCode.OK);
        reviewedImage.Content.Headers.ContentType!.MediaType.ShouldBe("image/png");
        reviewedImage.Headers.CacheControl!.NoStore.ShouldBeTrue();
        reviewer.DefaultRequestHeaders.Add("Idempotency-Key", "proof-reject");
        using var rejectedProof = await reviewer.PostAsJsonAsync($"/api/v1/web-admin/proofs/{proof.Id}/reject",
            new { reason = "Reference unreadable" }, Token);
        rejectedProof.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        var history = await guest.GetFromJsonAsync<WebProofDetails[]>(proofRoute, OrderJson, Token);
        history!.Single().DecisionReason.ShouldBe("Reference unreadable");
        using var resubmittedProof = await UploadProofAsync("proof-second");
        resubmittedProof.StatusCode.ShouldBe(HttpStatusCode.Created);
        var readyProof = (await resubmittedProof.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!;
        readyProof.Id.ShouldNotBe(proof.Id);
        (await db.WebPaymentProofEvents.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(3);
        (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(transactionsBefore);
        (await db.MoneyAccounts.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == wallet.Id, Token))
            .Balance.ShouldBe(0m);
        if (!await db.FinanceActivations.IgnoreQueryFilters().AnyAsync(row => row.BranchId == branch.Id, Token))
        {
            db.FinanceActivations.Add(new FinanceActivation
            {
                BranchId = branch.Id, ActivatedById = staff.Id, StartedAtUtc = Factory.Clock.UtcNow, Reason = "Receipt integration",
            });
            await db.SaveChangesAsync(Token);
        }

        async Task<HttpResponseMessage> ApproveProofAsync(long id, string key, string reference, decimal amount = 35m)
        {
            reviewer.DefaultRequestHeaders.Remove("Idempotency-Key");
            reviewer.DefaultRequestHeaders.Add("Idempotency-Key", key);
            return await reviewer.PostAsJsonAsync($"/api/v1/web-admin/proofs/{id}/approve",
                new { walletId = wallet.Id, amount, transferReference = reference }, Token);
        }

        using var mismatch = await ApproveProofAsync(readyProof.Id, "receipt-mismatch", "Transfer-001", 30m);
        mismatch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var firstReceipt = await ApproveProofAsync(readyProof.Id, "receipt-first", "TRANSFER-001");
        firstReceipt.StatusCode.ShouldBe(HttpStatusCode.OK);
        var receipt = (await firstReceipt.Content.ReadFromJsonAsync<WebReceiptDetails>(Token))!;
        receipt.RefundDue.ShouldBe(0m);
        using var receiptReplay = await ApproveProofAsync(readyProof.Id, "receipt-first", "TRANSFER-001");
        receiptReplay.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await receiptReplay.Content.ReadFromJsonAsync<WebReceiptDetails>(Token))!.Id.ShouldBe(receipt.Id);

        using var reusedUpload = await UploadProofAsync("proof-reused");
        reusedUpload.StatusCode.ShouldBe(HttpStatusCode.Created);
        var reused = (await reusedUpload.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!;
        using var reusedReceipt = await ApproveProofAsync(reused.Id, "receipt-reused", "Transfer-001");
        reusedReceipt.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var excessUpload = await UploadProofAsync("proof-excess", "Transfer-002");
        excessUpload.StatusCode.ShouldBe(HttpStatusCode.Created);
        var excess = (await excessUpload.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!;
        using var excessReceipt = await ApproveProofAsync(excess.Id, "receipt-excess", "Transfer-002");
        excessReceipt.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await excessReceipt.Content.ReadFromJsonAsync<WebReceiptDetails>(Token))!.RefundDue.ShouldBe(15m);

        using var lateUpload = await UploadProofAsync("proof-late", "Transfer-003");
        lateUpload.StatusCode.ShouldBe(HttpStatusCode.Created);
        var late = (await lateUpload.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!;

        guest.DefaultRequestHeaders.Add("Idempotency-Key", "different-submit");
        var orderId = await db.WebOrders.IgnoreQueryFilters().Where(row => row.PublicId == order.Id)
            .Select(row => row.Id).SingleAsync(Token);
        Factory.Clock.Advance(TimeSpan.FromMinutes(1));
        var previousRate = await db.ShippingRates.SingleAsync(row => row.CompanyId == company.Id && row.EffectiveToUtc == null, Token);
        previousRate.EffectiveToUtc = Factory.Clock.UtcNow;
        await db.SaveChangesAsync(Token);
        db.ShippingRates.Add(new ShippingRate
        {
            CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 40m, CreatedById = staff.Id,
            CreatedAtUtc = Factory.Clock.UtcNow, EffectiveFromUtc = Factory.Clock.UtcNow,
        });
        await db.SaveChangesAsync(Token);

        using var admin = Factory.CreateClient();
        await UseTokenAsync(admin, staff);
        var adminDetailsRoute = $"/api/v1/web-admin/orders/{orderId}";
        using var publicDetails = await guest.GetAsync(adminDetailsRoute, Token);
        publicDetails.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var unrelatedBranch = new Elmahata.Domain.Branches.Branch { Name = "Unrelated checkout branch" };
        db.Branches.Add(unrelatedBranch);
        await db.SaveChangesAsync(Token);
        using var foreignDetails = await admin.GetAsync(adminDetailsRoute + $"?branchId={unrelatedBranch.Id}", Token);
        foreignDetails.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var adminDetailsResponse = await admin.GetAsync(adminDetailsRoute, Token);
        adminDetailsResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        adminDetailsResponse.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var detailJson = await adminDetailsResponse.Content.ReadFromJsonAsync<JsonElement>(Token);
        foreach (var field in new[] { "address", "phone", "recipientName", "guestSessionId", "accountId", "proofs" })
            detailJson.TryGetProperty(field, out _).ShouldBeFalse(field);
        var adminDetails = detailJson.Deserialize<WebOrderAdminDetails>(OrderJson)!;
        adminDetails.PublicId.ShouldBe(order.Id);
        adminDetails.BranchId.ShouldBe(branch.Id);
        adminDetails.Status.ShouldBe(WebOrderStatus.PendingReview);
        adminDetails.Reservation.IsCurrent.ShouldBeTrue();
        adminDetails.Reservation.Status.ShouldBe(Elmahata.Domain.Promotions.WebBenefitStatus.Pending);
        adminDetails.Lines.Single().Quantity.ShouldBe(1);
        adminDetails.Payments.Applied.ShouldBe(order.Total);
        adminDetails.HasPendingPaymentProof.ShouldBeTrue();
        adminDetails.Shipment.ShouldBeNull();

        string requotePath = $"/api/v1/web-admin/orders/{orderId}/requote";
        var otherGovernorate = await db.Governorates.FirstAsync(row => row.Id != governorate.Id && row.IsActive, Token);
        var newDestination = new { address = new { governorateId = otherGovernorate.Id, city = "New City", address = "New Street" } };

        SetAdminKey("requote-no-route");
        using var noDestinationRoute = await admin.PostAsJsonAsync(requotePath, newDestination, Token);
        noDestinationRoute.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await db.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.VariantId == stockVariant, Token))
            .ReservedQuantity.ShouldBe(2);
        (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{order.Id}", OrderJson, Token))!.Status
            .ShouldBe(WebOrderStatus.PendingReview);

        db.WebDeliveryRoutes.Add(new WebDeliveryRoute
        {
            BranchId = branch.Id, CompanyId = company.Id, GovernorateId = otherGovernorate.Id, IsActive = true,
        });
        db.ShippingRates.Add(new ShippingRate
        {
            CompanyId = company.Id, GovernorateId = otherGovernorate.Id, Amount = 40m, CreatedById = staff.Id,
            CreatedAtUtc = Factory.Clock.UtcNow, EffectiveFromUtc = Factory.Clock.UtcNow,
        });
        await db.SaveChangesAsync(Token);
        SetAdminKey("requote-integration");
        using var proposed = await admin.PostAsJsonAsync(requotePath, newDestination, Token);
        proposed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var proposal = (await proposed.Content.ReadFromJsonAsync<WebCheckoutDetails>(Token))!;
        proposal.Total.ShouldBe(60m);
        var pending = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{order.Id}", OrderJson, Token))!;
        pending.Status.ShouldBe(WebOrderStatus.AwaitingApproval);
        var requoteRecovery = await CaptureOrderCodeAsync(order.Id);
        requoteRecovery.Phone.ShouldBe("+201012345678");
        requoteRecovery.Code.Length.ShouldBe(6);
        pending.ProposedQuote!.Id.ShouldBe(proposal.Id);
        pending.Total.ShouldBe(55m);
        pending.Address.ShouldBe(order.Address);
        proposal.Address.GovernorateId.ShouldBe(otherGovernorate.Id);
        proposal.Address.Address.ShouldBe("New Street");
        proposal.Address.Phone.ShouldBe(order.Address.Phone);
        proposal.Address.WhatsApp.ShouldBe(order.Address.WhatsApp);
        proposal.Address.RecipientName.ShouldBe(order.Address.RecipientName);
        (await db.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.VariantId == stockVariant, Token))
            .ReservedQuantity.ShouldBe(1);

        string acceptPath = orders + $"/{order.Id}/accept-quote";
        var acceptance = new { quoteId = proposal.Id };
        var stockRows = db.StockLevels.IgnoreQueryFilters().Where(row => row.VariantId == stockVariant && row.BranchId == branch.Id);
        await stockRows.ExecuteUpdateAsync(set => set.SetProperty(row => row.Quantity, 1), Token);
        using var unavailableStock = await guest.PostAsJsonAsync(acceptPath, acceptance, Token);
        unavailableStock.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await db.WebOrderAttempts.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        var stillPending = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{order.Id}", OrderJson, Token))!;
        stillPending.ProposedQuote!.Id.ShouldBe(proposal.Id);
        stillPending.Address.ShouldBe(order.Address);
        await stockRows.ExecuteUpdateAsync(set => set.SetProperty(row => row.Quantity, 2), Token);

        using var approve = await guest.PostAsJsonAsync(acceptPath, acceptance, Token);
        approve.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var approvalReplay = await guest.PostAsJsonAsync(acceptPath, acceptance, Token);
        approvalReplay.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{order.Id}", OrderJson, Token))!;
        updated.Number.ShouldBe(order.Number);
        updated.Status.ShouldBe(WebOrderStatus.PendingReview);
        updated.Total.ShouldBe(60m);
        updated.Address.ShouldBe(proposal.Address);
        updated.Shipping.GovernorateId.ShouldBe(otherGovernorate.Id);
        updated.Payments!.Applied.ShouldBe(pending.Payments!.Applied);
        updated.ExpiresAtUtc.ShouldBe(order.ExpiresAtUtc);
        (await db.WebOrderAttempts.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
        (await db.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.VariantId == stockVariant, Token))
            .ReservedQuantity.ShouldBe(2);

        var store = await db.WebStoreSettings.IgnoreQueryFilters().SingleAsync(row => row.BranchId == branch.Id, Token);
        store.HoldMinutes = 2880;
        await db.SaveChangesAsync(Token);
        Factory.Clock.Advance(TimeSpan.FromHours(24));
        using var worker = new WebOrderExpiryWorker(Factory.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<WebOrderExpiryWorker>.Instance);
        await worker.RunBatchAsync(Token);
        await worker.RunBatchAsync(Token);

        var expired = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{order.Id}", OrderJson, Token))!;
        expired.Status.ShouldBe(WebOrderStatus.Expired);
        expired.ExpiresAtUtc.ShouldBe(order.ExpiresAtUtc);
        expired.Payments!.Applied.ShouldBe(0m);
        expired.Payments.RefundDue.ShouldBe(70m);

        await UseTokenAsync(reviewer, staff);
        using var lateReceipt = await ApproveProofAsync(late.Id, "receipt-late", "Transfer-003");
        lateReceipt.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await lateReceipt.Content.ReadFromJsonAsync<WebReceiptDetails>(Token))!.RefundDue.ShouldBe(35m);
        var captured = await db.WebReceipts.IgnoreQueryFilters().AsNoTracking().Select(row => row.MoneyTransactionId).ToArrayAsync(Token);
        captured.Length.ShouldBe(3);
        var ledger = await db.MoneyEntries.IgnoreQueryFilters().AsNoTracking().Where(row => captured.Contains(row.TransactionId))
            .OrderBy(row => row.Id).ToListAsync(Token);
        ledger.Select(row => row.SignedAmount).ShouldBe(new[] { 35m, 35m, 35m });
        ledger.Select(row => row.BalanceAfter).ShouldBe(new[] { 35m, 70m, 105m });
        (await db.WebRefundDues.IgnoreQueryFilters().SumAsync(row => row.DueAmount, Token)).ShouldBe(105m);
        (await db.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.VariantId == stockVariant, Token))
            .ReservedQuantity.ShouldBe(1);
        (await db.WebOrderEvents.IgnoreQueryFilters().CountAsync(row => row.OrderId == orderId &&
            row.Kind == nameof(WebOrderStatus.Expired) && row.ToStatus == WebOrderStatus.Expired, Token)).ShouldBe(1);
        async Task<WebOrderDetails> SubmitAgainAsync(string key)
        {
            using var preview = await guest.PostAsJsonAsync(route, new { cartVersion = updatedCart.Version, address }, Token);
            preview.StatusCode.ShouldBe(HttpStatusCode.OK);
            var fresh = (await preview.Content.ReadFromJsonAsync<WebCheckoutDetails>(Token))!;
            guest.DefaultRequestHeaders.Remove("Idempotency-Key");
            guest.DefaultRequestHeaders.Add("Idempotency-Key", key);
            using var created = await guest.PostAsJsonAsync(orders, new { quoteId = fresh.Id }, Token);
            created.StatusCode.ShouldBe(HttpStatusCode.Created);
            return (await created.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token))!;
        }

        var cancellable = await SubmitAgainAsync("new-for-cancel");
        using var cancelled = await guest.PostAsync(orders + $"/{cancellable.Id}/cancel", null, Token);
        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var cancelledAgain = await guest.PostAsync(orders + $"/{cancellable.Id}/cancel", null, Token);
        cancelledAgain.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{cancellable.Id}", OrderJson, Token))!.Status
            .ShouldBe(WebOrderStatus.Cancelled);

        var rejectable = await SubmitAgainAsync("new-for-reject");
        var rejectId = await db.WebOrders.IgnoreQueryFilters().Where(row => row.PublicId == rejectable.Id)
            .Select(row => row.Id).SingleAsync(Token);
        admin.DefaultRequestHeaders.Remove("Idempotency-Key");
        await UseTokenAsync(admin, staff);
        admin.DefaultRequestHeaders.Add("Idempotency-Key", "reject-integration");
        using var rejected = await admin.PostAsJsonAsync($"/api/v1/web-admin/orders/{rejectId}/reject",
            new { reason = "Unable to deliver" }, Token);
        rejected.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rejection = await db.WebOrderEvents.IgnoreQueryFilters().SingleAsync(row => row.OrderId == rejectId &&
            row.ToStatus == WebOrderStatus.Rejected, Token);
        rejection.StaffId.ShouldBe(staff.Id);
        rejection.Reason.ShouldBe("Unable to deliver");
        (await db.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.VariantId == stockVariant, Token))
            .ReservedQuantity.ShouldBe(1);
        var deliverable = await SubmitAgainAsync("new-for-fulfillment");
        var deliveryId = await db.WebOrders.IgnoreQueryFilters().Where(row => row.PublicId == deliverable.Id)
            .Select(row => row.Id).SingleAsync(Token);
        proofRoute = orders + $"/{deliverable.Id}/payment-proofs";
        guest.DefaultRequestHeaders.Remove("Idempotency-Key");
        using var paidProof = await UploadProofAsync("proof-for-fulfillment", "Transfer-004");
        paidProof.StatusCode.ShouldBe(HttpStatusCode.Created);
        var paid = (await paidProof.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!;
        var confirmRoute = $"/api/v1/web-admin/orders/{deliveryId}/confirm";
        SetAdminKey("fulfill-integration");
        using var pendingProofConflict = await admin.PostAsJsonAsync(confirmRoute, new { }, Token);
        pendingProofConflict.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await pendingProofConflict.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString()
            .ShouldBe("web_order_payment_proof_pending");
        (await db.WebFulfillments.IgnoreQueryFilters().AnyAsync(row => row.OrderId == deliveryId, Token)).ShouldBeFalse();
        (await db.ShippingOrders.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(0);
        var stillHeld = await db.StockLevels.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(row => row.VariantId == stockVariant, Token);
        stillHeld.ReservedQuantity.ShouldBe(2);
        stillHeld.Quantity.ShouldBe(2);

        var uploadDuringConfirmation = UploadProofAsync("proof-to-reject", "Transfer-005");
        var confirmDuringUpload = admin.PostAsJsonAsync(confirmRoute, new { }, Token);
        await Task.WhenAll(uploadDuringConfirmation, confirmDuringUpload);
        using var unnecessaryProof = await uploadDuringConfirmation;
        using var concurrentConfirmation = await confirmDuringUpload;
        unnecessaryProof.StatusCode.ShouldBe(HttpStatusCode.Created);
        concurrentConfirmation.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await concurrentConfirmation.Content.ReadFromJsonAsync<JsonElement>(Token)).GetProperty("code").GetString()
            .ShouldBe("web_order_payment_proof_pending");
        var rejectedId = (await unnecessaryProof.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!.Id;
        reviewer.DefaultRequestHeaders.Remove("Idempotency-Key");
        reviewer.DefaultRequestHeaders.Add("Idempotency-Key", "reject-extra-before-fulfillment");
        using var rejectedExtra = await reviewer.PostAsJsonAsync($"/api/v1/web-admin/proofs/{rejectedId}/reject",
            new { reason = "No matching wallet transfer" }, Token);
        rejectedExtra.StatusCode.ShouldBe(HttpStatusCode.NoContent);

        using var approvedPayment = await ApproveProofAsync(paid.Id, "receipt-for-fulfillment", "Transfer-004");
        approvedPayment.StatusCode.ShouldBe(HttpStatusCode.OK);

        var sequence = await db.DocumentSequences.IgnoreQueryFilters().SingleAsync(row =>
            row.BranchId == branch.Id && row.DocType == DocumentType.ShippingOrder && row.Year == 0, Token);
        var previousNumber = sequence.LastNumber;
        sequence.LastNumber = long.MaxValue;
        await db.SaveChangesAsync(Token);
        admin.DefaultRequestHeaders.Remove("Idempotency-Key");
        admin.DefaultRequestHeaders.Add("Idempotency-Key", "fulfill-integration");
        using var failedFulfillment = await admin.PostAsJsonAsync(confirmRoute, new { }, Token);
        failedFulfillment.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await db.WebFulfillments.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(0);
        (await db.ShippingOrders.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(0);
        var rolledBack = await db.StockLevels.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(row => row.VariantId == stockVariant, Token);
        rolledBack.ReservedQuantity.ShouldBe(2);
        rolledBack.Quantity.ShouldBe(2);
        (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{deliverable.Id}", OrderJson, Token))!.Status
            .ShouldBe(WebOrderStatus.PendingReview);
        (await db.DocumentSequences.IgnoreQueryFilters().AsNoTracking().SingleAsync(row =>
            row.BranchId == branch.Id && row.DocType == DocumentType.ShippingOrder && row.Year == 0, Token))
            .LastNumber.ShouldBe(long.MaxValue);
        sequence.LastNumber = previousNumber;
        await db.SaveChangesAsync(Token);

        using var fulfilled = await admin.PostAsJsonAsync(confirmRoute, new { }, Token);
        fulfilled.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = (await fulfilled.Content.ReadFromJsonAsync<WebFulfillmentResult>(OrderJson, Token))!;
        result.Status.ShouldBe(WebOrderStatus.Fulfilled);
        result.Shipment!.Number.ShouldStartWith("SH");
        result.Shipment.Status.ShouldBe(ShippingStatus.Ready);
        result.Shipment.PaidAtDispatch.ShouldBe(35m);
        result.Shipment.CodExpected.ShouldBe(25m);
        var fulfilledDetails = (await admin.GetFromJsonAsync<WebOrderAdminDetails>(
            $"/api/v1/web-admin/orders/{deliveryId}", OrderJson, Token))!;
        fulfilledDetails.Status.ShouldBe(WebOrderStatus.Fulfilled);
        fulfilledDetails.Reservation.Status.ShouldBe(Elmahata.Domain.Promotions.WebBenefitStatus.Confirmed);
        fulfilledDetails.HasPendingPaymentProof.ShouldBeFalse();
        fulfilledDetails.Shipment!.Id.ShouldBe(result.Shipment.Id);
        fulfilledDetails.Shipment.PaidAtDispatch.ShouldBe(35m);
        fulfilledDetails.Shipment.CodExpected.ShouldBe(25m);
        using var fulfilledAgain = await admin.PostAsJsonAsync(confirmRoute, new { }, Token);
        fulfilledAgain.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await fulfilledAgain.Content.ReadFromJsonAsync<WebFulfillmentResult>(OrderJson, Token))!.Shipment!.Id
            .ShouldBe(result.Shipment.Id);
        var finalStock = await db.StockLevels.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(row => row.VariantId == stockVariant, Token);
        finalStock.ReservedQuantity.ShouldBe(1);
        finalStock.Quantity.ShouldBe(1);
        (await db.WebFulfillmentLines.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await db.ShippingOrders.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await db.StockMovements.IgnoreQueryFilters().CountAsync(row =>
            row.SourceType == DocumentType.WebOrder && row.SourceId == deliveryId, Token)).ShouldBe(1);
        void SetAdminKey(string key)
        {
            admin.DefaultRequestHeaders.Remove("Idempotency-Key");
            admin.DefaultRequestHeaders.Add("Idempotency-Key", key);
        }

        async Task DispatchAsync(long shipmentId, string tracking)
        {
            using var response = await admin.PostAsJsonAsync($"/api/v1/shipping-orders/{shipmentId}/dispatch",
                new { trackingNo = tracking }, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
        }

        async Task<HttpResponseMessage> DeliverAsync(long shipmentId, string key, decimal collected)
        {
            SetAdminKey(key);
            return await admin.PostAsJsonAsync($"/api/v1/shipping-orders/{shipmentId}/deliver",
                new { codCollected = collected }, Token);
        }

        var reviewPath = orders + $"/{deliverable.Id}/reviews";
        using var earlyReview = await guest.PostAsJsonAsync(reviewPath, new { stars = 5 }, Token);
        earlyReview.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var webShipment = result.Shipment.Id;
        await DispatchAsync(webShipment, "WEB-TRACK-001");
        using var review = await DeliverAsync(webShipment, "web-review", 26m);
        review.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var reviewReplay = await DeliverAsync(webShipment, "web-review", 26m);
        reviewReplay.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await db.CarrierEntries.IgnoreQueryFilters().AnyAsync(row => row.ShippingOrderId == webShipment, Token)).ShouldBeFalse();
        using var delivered = await DeliverAsync(webShipment, "web-deliver", 25m);
        delivered.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var deliveredAgain = await DeliverAsync(webShipment, "web-deliver", 25m);
        deliveredAgain.StatusCode.ShouldBe(HttpStatusCode.OK);
        var tracking = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{deliverable.Id}", OrderJson, Token))!.Shipment!;
        tracking.Number.ShouldBe(result.Shipment.Number);
        tracking.Status.ShouldBe(ShippingStatus.Delivered);
        tracking.TrackingNo.ShouldBe("WEB-TRACK-001");
        tracking.DeliveredAtUtc.ShouldNotBeNull();
        var webEvents = await db.WebOrderEvents.IgnoreQueryFilters().Where(row => row.OrderId == deliveryId &&
            row.EventKey.StartsWith("shipping-event:")).OrderBy(row => row.Id).Select(row => row.Kind).ToArrayAsync(Token);
        webEvents.ShouldBe(new[] { "ShippingDispatched", "ShippingDeliveryReview", "ShippingDelivered" });

        // Exercise the three other prepayment shapes using the same order and dispatch APIs.
        await db.StockLevels.IgnoreQueryFilters().Where(row => row.BranchId == branch.Id && row.VariantId == stockVariant)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Quantity, row => row.Quantity + 3), Token);
        foreach (var (prepaid, cod) in new[] { (0m, 60m), (40m, 20m), (60m, 0m) })
        {
            var another = await SubmitAgainAsync($"shipping-order-{prepaid}");
            proofRoute = orders + $"/{another.Id}/payment-proofs";
            guest.DefaultRequestHeaders.Remove("Idempotency-Key");
            if (prepaid > 0m)
            {
                var reference = $"shipping-proof-{prepaid}";
                using var attachment = await UploadProofAsync(reference, reference, prepaid);
                attachment.StatusCode.ShouldBe(HttpStatusCode.Created);
                var evidence = (await attachment.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!;
                using var receiptForShipment = await ApproveProofAsync(evidence.Id, $"shipping-paid-{prepaid}", reference, prepaid);
                receiptForShipment.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            var nextId = await db.WebOrders.IgnoreQueryFilters().Where(row => row.PublicId == another.Id)
                .Select(row => row.Id).SingleAsync(Token);
            SetAdminKey($"shipping-fulfill-{prepaid}");
            using var nextFulfillment = await admin.PostAsJsonAsync($"/api/v1/web-admin/orders/{nextId}/confirm", new { }, Token);
            nextFulfillment.StatusCode.ShouldBe(HttpStatusCode.OK);
            var next = (await nextFulfillment.Content.ReadFromJsonAsync<WebFulfillmentResult>(OrderJson, Token))!.Shipment!;
            next.PaidAtDispatch.ShouldBe(prepaid);
            next.CodExpected.ShouldBe(cod);
            await DispatchAsync(next.Id, $"WEB-TRACK-{nextId}");
            using var nextDelivery = await DeliverAsync(next.Id, $"shipping-deliver-{prepaid}", cod);
            nextDelivery.StatusCode.ShouldBe(HttpStatusCode.OK);
            (await db.CarrierEntries.IgnoreQueryFilters().Where(row => row.ShippingOrderId == next.Id)
                .SumAsync(row => row.SignedAmount, Token)).ShouldBe(cod - 40m);
        }

        var webParcel = await db.ShippingOrders.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == webShipment, Token);
        var terminal = new Terminal { BranchId = branch.Id, Name = "Mixed carrier test", MachineKey = "mixed-carrier-test" };
        db.Terminals.Add(terminal);
        await db.SaveChangesAsync(Token);
        var shift = Shift.Open(branch.Id, terminal.Id, staff.Id, Factory.Clock.UtcNow, 0m);
        db.Shifts.Add(shift);
        await db.SaveChangesAsync(Token);

        var purchased = await PurchaseJourneyItemAsync(admin, db, branch.Id, "Mixed carrier goods");
        SetAdminKey("cashier-mixed-sale");
        using var cashierPost = await admin.PostAsJsonAsync("/api/v1/sale-invoices", new PostSaleRequest
        {
            MachineKey = terminal.MachineKey, CustomerId = webParcel.CustomerId, ExpectedTotal = 60m,
            Lines = [new() { VariantId = purchased.Id, Quantity = 1, ExpectedCatalogUnitPrice = 20m }],
            Delivery = new PostSaleDeliveryRequest
            {
                RecipientName = "Recipient", RecipientPhone = "01012345678", City = "City", Address = "Street",
                Shipping = new SaleShippingRateSelection
                {
                    CompanyId = company.Id, GovernorateId = governorate.Id, ExpectedRateId = webParcel.RateId,
                },
            },
        }, Token);
        await ExpectJourneyStatusAsync(cashierPost, HttpStatusCode.Created);
        var cashierInvoice = (await cashierPost.Content.ReadFromJsonAsync<PostedSale>(OrderJson, Token)).ShouldNotBeNull();
        var cashierParcel = cashierInvoice.Shipment.ShouldNotBeNull();
        cashierParcel.CodExpected.ShouldBe(60m);
        (await db.ShippingOrders.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == cashierParcel.Id, Token))
            .SourceKind.ShouldBe(ShippingSourceKind.Cashier);

        await DispatchAsync(cashierParcel.Id, "POS-TRACK-001");
        using var cashierDelivery = await DeliverAsync(cashierParcel.Id, "cashier-mixed-deliver", 60m);
        cashierDelivery.StatusCode.ShouldBe(HttpStatusCode.OK);

        SetAdminKey("mixed-carrier-settlement");
        using var settlement = await admin.PostAsJsonAsync("/api/v1/shipping-settlements", new PostCarrierSettlementRequest
        {
            BranchId = branch.Id, CompanyId = company.Id, ClientSettlementKey = Guid.NewGuid(), AccountId = wallet.Id,
            Lines = [new(webShipment, -15m), new(cashierParcel.Id, 20m)],
        }, Token);
        settlement.StatusCode.ShouldBe(HttpStatusCode.Created);
        var posted = (await settlement.Content.ReadFromJsonAsync<PostedCarrierSettlement>(OrderJson, Token))!;
        posted.NetAmount.ShouldBe(5m);
        posted.Lines.Count.ShouldBe(2);
        posted.MoneyTransactionId.ShouldNotBeNull();
        var statement = (await admin.GetFromJsonAsync<CarrierStatement>(
            $"/api/v1/shipping-companies/{company.Id}/statement?branchId={branch.Id}", OrderJson, Token))!;
        var webRow = statement.Shipments.Items.Single(row => row.ShippingOrderId == webShipment);
        var cashierRow = statement.Shipments.Items.Single(row => row.ShippingOrderId == cashierParcel.Id);
        webRow.WebOrderNumber.ShouldBe(deliverable.Number);
        cashierRow.SaleInvoiceNumber.ShouldBe(cashierInvoice.Number);
        webRow.OpenBalance.ShouldBe(0m);
        cashierRow.OpenBalance.ShouldBe(0m);

        async Task<(WebOrderDetails Order, SaleShipment Shipment, long OrderId)> FulfillForClosureAsync(string key, decimal prepaid,
            long[]? productUnitIds = null)
        {
            var placed = await SubmitAgainAsync(key);
            var id = await db.WebOrders.IgnoreQueryFilters().Where(row => row.PublicId == placed.Id)
                .Select(row => row.Id).SingleAsync(Token);
            if (prepaid > 0m)
            {
                proofRoute = orders + $"/{placed.Id}/payment-proofs";
                guest.DefaultRequestHeaders.Remove("Idempotency-Key");
                using var proofResponse = await UploadProofAsync($"{key}-proof", key, prepaid);
                proofResponse.StatusCode.ShouldBe(HttpStatusCode.Created);
                var proof = (await proofResponse.Content.ReadFromJsonAsync<WebProofDetails>(OrderJson, Token))!;
                using var receipt = await ApproveProofAsync(proof.Id, $"{key}-paid", key, prepaid);
                receipt.StatusCode.ShouldBe(HttpStatusCode.OK);
            }

            IReadOnlyList<WebFulfillmentSelection> serials = [];
            if (productUnitIds is { Length: > 0 })
            {
                var lines = await admin.GetFromJsonAsync<WebFulfillmentLineDetails[]>($"/api/v1/web-admin/orders/{id}/fulfillment-lines", OrderJson, Token);
                serials = [new() { PriceLineId = lines!.Single().PriceLineId, ProductUnitIds = productUnitIds }];
            }
            SetAdminKey($"{key}-fulfill");
            using var response = await admin.PostAsJsonAsync($"/api/v1/web-admin/orders/{id}/confirm",
                new WebFulfillmentRequest { Serials = serials }, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            return (placed, (await response.Content.ReadFromJsonAsync<WebFulfillmentResult>(OrderJson, Token))!.Shipment!, id);
        }

        async Task<HttpResponseMessage> ChangeShippingAsync(long id, string action, string key, object body)
        {
            SetAdminKey(key);
            return await admin.PostAsJsonAsync($"/api/v1/shipping-orders/{id}/{action}", body, Token);
        }

        async Task<int> GoodsAsync() => await db.StockLevels.IgnoreQueryFilters()
            .Where(row => row.BranchId == branch.Id && row.VariantId == stockVariant).Select(row => row.Quantity).SingleAsync(Token);

        await db.StockLevels.IgnoreQueryFilters().Where(row => row.BranchId == branch.Id && row.VariantId == stockVariant)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Quantity, row => row.Quantity + 1), Token);
        var ready = await FulfillForClosureAsync("cancel-web-shipment", 35m);
        var beforeCancel = await GoodsAsync();
        var closeRequest = new { reason = "Customer cancelled" };
        var shippingUser = await AddStaffAsync(Elmahata.Domain.Identity.UserType.DesktopStaff);
        var shippingStaff = await db.Users.SingleAsync(row => row.Id == shippingUser.Id, Token);
        shippingStaff.BranchId = branch.Id;
        await db.SaveChangesAsync(Token);
        await SetPermissionAsync(shippingStaff.Id, "ShippingOrders.Approve", Elmahata.Domain.Identity.PermissionEffect.Allow);
        using var shippingClient = Factory.CreateClient();
        await UseTokenAsync(shippingClient, shippingStaff);

        var webUser = await AddStaffAsync(Elmahata.Domain.Identity.UserType.WebStaff);
        await SetPermissionAsync(webUser.Id, "WebOrders.Approve", Elmahata.Domain.Identity.PermissionEffect.Allow);
        using var webClient = Factory.CreateClient();
        await UseTokenAsync(webClient, webUser);

        var cashier = await AddStaffAsync(Elmahata.Domain.Identity.UserType.DesktopStaff, isCashier: true);
        using var cashierClient = Factory.CreateClient();
        await UseTokenAsync(cashierClient, cashier);

        string closePath = $"/api/v1/shipping-orders/{ready.Shipment.Id}/cancel-web";
        async Task<HttpResponseMessage> StaffCloseAsync(HttpClient client, string path, string key, object body)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        using var deniedShipping = await StaffCloseAsync(shippingClient, closePath, "cancel-ready", closeRequest);
        deniedShipping.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var deniedWeb = await StaffCloseAsync(webClient, closePath, "cancel-ready-web", closeRequest);
        deniedWeb.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var deniedCashier = await StaffCloseAsync(cashierClient, closePath, "cancel-ready-pos", closeRequest);
        deniedCashier.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GoodsAsync()).ShouldBe(beforeCancel);

        await SetPermissionAsync(shippingStaff.Id, "ShippingOrders.CloseWeb", Elmahata.Domain.Identity.PermissionEffect.Allow);
        using var deniedBranch = await StaffCloseAsync(shippingClient, closePath + $"?branchId={unrelatedBranch.Id}",
            "cancel-ready-other-branch", closeRequest);
        deniedBranch.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        (await GoodsAsync()).ShouldBe(beforeCancel);

        using var aborted = await StaffCloseAsync(shippingClient, closePath, "cancel-ready", closeRequest);
        aborted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cancellation = (await aborted.Content.ReadFromJsonAsync<ClosedWebShipment>(OrderJson, Token))!;
        cancellation.Shipment.Status.ShouldBe(ShippingStatus.Cancelled);
        cancellation.RefundDue.ShouldBe(35m);
        var cancelledDueId = await db.WebRefundDues.IgnoreQueryFilters()
            .Where(row => row.OrderId == ready.OrderId).Select(row => row.Id).SingleAsync(Token);
        using var deniedPayout = await StaffCloseAsync(shippingClient, $"/api/v1/web-admin/refunds/{cancelledDueId}/pay",
            "shipping-cannot-pay", new { });
        deniedPayout.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var deniedSettlement = await StaffCloseAsync(shippingClient, "/api/v1/shipping-settlements",
            "shipping-cannot-settle", new { });
        deniedSettlement.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var cancelledReplay = await StaffCloseAsync(shippingClient, closePath, "cancel-ready", closeRequest);
        cancelledReplay.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GoodsAsync()).ShouldBe(beforeCancel + 1);
        using var closedDispatch = await ChangeShippingAsync(ready.Shipment.Id, "dispatch", "dispatch-cancelled", new { trackingNo = "CLOSED-1" });
        closedDispatch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await db.CarrierEntries.IgnoreQueryFilters().AnyAsync(row => row.ShippingOrderId == ready.Shipment.Id, Token)).ShouldBeFalse();

        // Reuse the fixture's available quantity with an actual serialized unit for the refusal path.
        var productId = await db.ProductVariants.Where(row => row.Id == stockVariant).Select(row => row.ProductId).SingleAsync(Token);
        await db.Products.Where(row => row.Id == productId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.IsSerialTracked, true), Token);
        var piece = new ProductUnit
        {
            BranchId = branch.Id, VariantId = stockVariant, Location = StockLocation.Goods,
            Status = ProductUnitStatus.InStock, Condition = ProductUnitCondition.New,
            Serial1 = "WEB-REFUSAL-SERIAL-1", Serial2 = "WEB-REFUSAL-SERIAL-2", UnitCost = 8m,
        };
        db.ProductUnits.Add(piece);
        await db.SaveChangesAsync(Token);
        var refusedOrder = await FulfillForClosureAsync("refuse-web-shipment", 35m, [piece.Id]);

        // Seed an order fulfilled before the pending-proof rule, to exercise legacy settlement.
        var legacyOrder = await db.WebOrders.IgnoreQueryFilters().AsNoTracking()
            .SingleAsync(row => row.Id == refusedOrder.OrderId, Token);
        var existingMediaId = await db.WebPaymentProofs.IgnoreQueryFilters().Where(row => row.Id == readyProof.Id)
            .Select(row => row.MediaId).SingleAsync(Token);
        var proofBytes = await db.WebPaymentProofContents.IgnoreQueryFilters().Where(row => row.MediaId == existingMediaId)
            .Select(row => row.Bytes).SingleAsync(Token);
        var legacyMedia = new WebMedia
        {
            BranchId = branch.Id, Purpose = WebMediaPurpose.PaymentProof, ObjectKey = Guid.NewGuid(),
            ContentType = "image/png", SizeBytes = proofBytes.Length, UploadedAtUtc = Factory.Clock.UtcNow,
            OwnerAccountId = legacyOrder.AccountId, OwnerSessionId = legacyOrder.GuestSessionId,
        };
        db.WebPaymentProofContents.Add(new WebPaymentProofContent { Media = legacyMedia, Bytes = proofBytes });
        await db.SaveChangesAsync(Token);
        var pendingRefusalProof = new WebPaymentProof
        {
            BranchId = branch.Id, OrderId = legacyOrder.Id, MediaId = legacyMedia.Id, DestinationWalletId = wallet.Id,
            DeclaredAmount = 20m, TransferReference = "refusal-late-transfer",
            NormalizedReference = "REFUSAL-LATE-TRANSFER", Status = WebPaymentProofStatus.Pending,
            SubmittedAtUtc = Factory.Clock.UtcNow,
        };
        db.WebPaymentProofs.Add(pendingRefusalProof);
        await db.SaveChangesAsync(Token);
        db.WebPaymentProofEvents.Add(new WebPaymentProofEvent
        {
            BranchId = branch.Id, ProofId = pendingRefusalProof.Id, Status = WebPaymentProofStatus.Pending,
            OccurredAtUtc = pendingRefusalProof.SubmittedAtUtc,
        });
        await db.SaveChangesAsync(Token);
        var beforeRefusal = await GoodsAsync();
        var refusedId = refusedOrder.Shipment.Id;
        SetAdminKey("dispatch-for-refusal");
        await DispatchAsync(refusedId, "REFUSED-WEB-1");
        using var refuse = await ChangeShippingAsync(refusedId, "refuse", "record-refusal",
            new { reason = "Refused at the door", outboundActual = 40m, returnActual = 5m });
        refuse.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var tooSoon = await ChangeShippingAsync(refusedId, "confirm-web-return", "return-too-soon", closeRequest);
        tooSoon.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GoodsAsync()).ShouldBe(beforeRefusal);
        (await db.DamagedStockLevels.IgnoreQueryFilters().AnyAsync(row => row.VariantId == stockVariant, Token)).ShouldBeFalse();

        using var receive = await ChangeShippingAsync(refusedId, "receive-return", "receive-refusal", new { });
        receive.StatusCode.ShouldBe(HttpStatusCode.OK);
        object Inspection(string serial) => new
        {
            lines = new[] { new { sourceLineNo = 1, quantity = 1, disposition = "Damaged",
                units = new[] { new { serial1 = serial, serial2 = piece.Serial2 } } } },
        };
        using var wrong = await ChangeShippingAsync(refusedId, "inspect-return", "inspect-wrong-serial", Inspection("WRONG-UNIT"));
        wrong.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var correct = await ChangeShippingAsync(refusedId, "inspect-return", "inspect-damaged", Inspection(piece.Serial1));
        correct.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await GoodsAsync()).ShouldBe(beforeRefusal);
        (await db.ProductUnits.IgnoreQueryFilters().Where(row => row.Id == piece.Id).Select(row => row.Status).SingleAsync(Token))
            .ShouldBe(ProductUnitStatus.Sold);
        using var assign = await ChangeShippingAsync(refusedId, "assign-refusal-loss", "assign-web-loss", new { lossBearer = "Customer" });
        assign.StatusCode.ShouldBe(HttpStatusCode.OK);
        string confirmWebReturn = $"/api/v1/shipping-orders/{refusedId}/confirm-web-return";
        using var deniedWebReturn = await StaffCloseAsync(webClient, confirmWebReturn, "web-cannot-close-return", closeRequest);
        deniedWebReturn.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var returned = await StaffCloseAsync(shippingClient, confirmWebReturn, "return-refused-web", closeRequest);
        returned.StatusCode.ShouldBe(HttpStatusCode.OK);
        var closed = (await returned.Content.ReadFromJsonAsync<ClosedWebShipment>(OrderJson, Token))!;
        closed.Shipment.Status.ShouldBe(ShippingStatus.Returned);
        closed.RefundDue.ShouldBe(0m);
        closed.CustomerChargeForReview.ShouldBe(10m);
        using var replayReturn = await StaffCloseAsync(shippingClient, confirmWebReturn, "return-refused-web", closeRequest);
        replayReturn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var returnedUnit = await db.ProductUnits.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.Id == piece.Id, Token);
        returnedUnit.Status.ShouldBe(ProductUnitStatus.Defective);
        returnedUnit.Location.ShouldBe(StockLocation.Damaged);
        returnedUnit.SoldAtUtc.ShouldBeNull();
        (await GoodsAsync()).ShouldBe(beforeRefusal);
        (await db.DamagedStockLevels.IgnoreQueryFilters().Where(row => row.VariantId == stockVariant)
            .Select(row => row.Quantity).SingleAsync(Token)).ShouldBe(1);
        (await db.CarrierEntries.IgnoreQueryFilters().Where(row => row.ShippingOrderId == refusedId)
            .OrderBy(row => row.Id).Select(row => row.SignedAmount).ToArrayAsync(Token)).ShouldBe(new[] { -40m, -5m });
        var refusedTracking = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{refusedOrder.Order.Id}", OrderJson, Token))!;
        refusedTracking.Shipment!.Status.ShouldBe(ShippingStatus.Returned);
        refusedTracking.Payments!.RefundDue.ShouldBe(0m);
        var refusal = await db.ShipmentReturns.IgnoreQueryFilters().SingleAsync(row => row.ShippingOrderId == refusedId, Token);
        refusal.WebCorrectionKey.ShouldBe($"web-shipment-return:{refusedId}");
        (await db.WebRefundDues.IgnoreQueryFilters().CountAsync(row => row.OrderId == refusedOrder.OrderId, Token)).ShouldBe(0);
        using var lateRefusalReceipt = await ApproveProofAsync(pendingRefusalProof.Id, "refusal-late-receipt", "refusal-late-transfer", 20m);
        lateRefusalReceipt.StatusCode.ShouldBe(HttpStatusCode.OK);
        var lateDue = await db.WebRefundDues.IgnoreQueryFilters().SingleAsync(row => row.OrderId == refusedOrder.OrderId, Token);
        lateDue.ReasonKind.ShouldBe(WebRefundDueReason.LateReceipt);
        string refusalRoute = $"/api/v1/web-admin/refusal-balances/{refusal.Id}";
        (await admin.GetFromJsonAsync<WebRefusalDetails>(refusalRoute, OrderJson, Token))!.RemainingForReview.ShouldBe(10m);
        var resolution = new { lateReceiptDueId = lateDue.Id, reason = "Apply verified late receipt" };
        SetAdminKey("resolve-refusal-late");
        using var resolved = await admin.PostAsJsonAsync(refusalRoute + "/resolve", resolution, Token);
        resolved.StatusCode.ShouldBe(HttpStatusCode.OK);
        var settlementOfRefusal = (await resolved.Content.ReadFromJsonAsync<WebRefusalDetails>(OrderJson, Token))!;
        settlementOfRefusal.AppliedFromPrepayment.ShouldBe(35m);
        settlementOfRefusal.AppliedFromLateReceipt.ShouldBe(10m);
        settlementOfRefusal.RemainingForReview.ShouldBe(0m);
        using var replayResolution = await admin.PostAsJsonAsync(refusalRoute + "/resolve", resolution, Token);
        replayResolution.StatusCode.ShouldBe(HttpStatusCode.OK);
        var resolvedOrder = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{refusedOrder.Order.Id}", OrderJson, Token))!;
        resolvedOrder.Payments!.RefundPaid.ShouldBe(0m);
        resolvedOrder.Payments.RefundOffset.ShouldBe(10m);
        resolvedOrder.Payments.RefundRemaining.ShouldBe(10m);

        await db.Products.Where(row => row.Id == productId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ReturnAllowed, true).SetProperty(row => row.ReturnDays, 7), Token);
        var firstPiece = new ProductUnit
        {
            BranchId = branch.Id, VariantId = stockVariant, Location = StockLocation.Goods, Status = ProductUnitStatus.InStock,
            Condition = ProductUnitCondition.New, Serial1 = "WEB-DELIVERED-1", Serial2 = "WEB-DELIVERED-2", UnitCost = 8m,
        };
        var secondPiece = new ProductUnit
        {
            BranchId = branch.Id, VariantId = stockVariant, Location = StockLocation.Goods, Status = ProductUnitStatus.InStock,
            Condition = ProductUnitCondition.New, Serial1 = "WEB-DELIVERED-3", Serial2 = "WEB-DELIVERED-4", UnitCost = 9m,
        };
        db.ProductUnits.AddRange(firstPiece, secondPiece);
        await db.SaveChangesAsync(Token);
        await db.StockLevels.IgnoreQueryFilters().Where(row => row.BranchId == branch.Id && row.VariantId == stockVariant)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Quantity, row => row.Quantity + 2), Token);
        using var twoPieces = await guest.PutAsJsonAsync(CartRoute + $"/items/{variant}", new { quantity = 2 }, Token);
        twoPieces.StatusCode.ShouldBe(HttpStatusCode.OK);
        updatedCart = (await twoPieces.Content.ReadFromJsonAsync<WebCartDetails>(Token))!;

        var completed = await FulfillForClosureAsync("delivered-web-return", 0m, [firstPiece.Id, secondPiece.Id]);
        var saleId = completed.OrderId;
        var completedParcel = completed.Shipment.Id;
        var lineInfo = (await admin.GetFromJsonAsync<WebFulfillmentLineDetails[]>(
            $"/api/v1/web-admin/orders/{saleId}/fulfillment-lines", OrderJson, Token))!.Single();
        string returnRoute = $"/api/v1/web-admin/orders/{saleId}/returns";
        var beforeReturn = await GoodsAsync();

        async Task<HttpResponseMessage> PostReturnAsync(string key, PostWebReturnRequest request)
        {
            SetAdminKey(key);
            return await admin.PostAsJsonAsync(returnRoute, request, Token);
        }

        PostWebReturnRequest ReturnRequest(Guid key, string serial1, string? serial2, SaleReturnDisposition disposition, decimal delivery) => new()
        {
            CorrectionKey = key, Reason = "Inspected delivered return", DeliveryFeeRefund = delivery,
            DeliveryRefundReason = delivery > 0m ? "Approved shipping refund" : null,
            Lines = [new()
            {
                PriceLineId = lineInfo.PriceLineId, Quantity = 1, Disposition = disposition,
                Units = [new() { Serial1 = serial1, Serial2 = serial2 }],
            }],
        };

        var firstReturn = ReturnRequest(Guid.NewGuid(), firstPiece.Serial1, firstPiece.Serial2, SaleReturnDisposition.Sellable, 15m);
        using var beforeDelivery = await PostReturnAsync("before-delivery-return", firstReturn);
        beforeDelivery.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        SetAdminKey("dispatch-delivered-return");
        await DispatchAsync(completedParcel, "WEB-TO-RETURN");
        using var completedDelivery = await DeliverAsync(completedParcel, "deliver-web-to-return", 80m);
        completedDelivery.StatusCode.ShouldBe(HttpStatusCode.OK);

        // A catalog edit after purchase must not change the agreed return policy.
        await db.Products.Where(row => row.Id == productId)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.ReturnAllowed, false), Token);
        var wrongUnit = ReturnRequest(Guid.NewGuid(), firstPiece.Serial1, secondPiece.Serial2, SaleReturnDisposition.Sellable, 0m);
        using var incorrectPair = await PostReturnAsync("return-wrong-pair", wrongUnit);
        incorrectPair.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await GoodsAsync()).ShouldBe(beforeReturn);

        using var firstResponse = await PostReturnAsync("first-delivered-return", firstReturn);
        firstResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var firstPosted = (await firstResponse.Content.ReadFromJsonAsync<WebReturnDetails>(OrderJson, Token))!;
        firstPosted.GoodsRefund.ShouldBe(20m);
        firstPosted.RefundDue.ShouldBe(35m);
        using var firstReplay = await PostReturnAsync("first-delivered-return", firstReturn);
        firstReplay.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var businessReplay = await PostReturnAsync("replay-first-with-new-header", firstReturn);
        businessReplay.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await businessReplay.Content.ReadFromJsonAsync<WebReturnDetails>(OrderJson, Token))!.Id.ShouldBe(firstPosted.Id);
        (await GoodsAsync()).ShouldBe(beforeReturn + 1);

        var repeatUnit = ReturnRequest(Guid.NewGuid(), firstPiece.Serial1, firstPiece.Serial2, SaleReturnDisposition.Sellable, 0m);
        using var repeated = await PostReturnAsync("same-unit-new-return", repeatUnit);
        repeated.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var excessiveFee = ReturnRequest(Guid.NewGuid(), secondPiece.Serial1, secondPiece.Serial2, SaleReturnDisposition.Damaged, 26m);
        using var excessFeeResponse = await PostReturnAsync("too-much-delivery-refund", excessiveFee);
        excessFeeResponse.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var secondReturn = ReturnRequest(Guid.NewGuid(), secondPiece.Serial1, secondPiece.Serial2, SaleReturnDisposition.Damaged, 25m);
        using var secondResponse = await PostReturnAsync("second-delivered-return", secondReturn);
        secondResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var secondPosted = (await secondResponse.Content.ReadFromJsonAsync<WebReturnDetails>(OrderJson, Token))!;
        secondPosted.RefundDue.ShouldBe(45m);
        var altered = ReturnRequest(secondReturn.CorrectionKey, secondPiece.Serial1, secondPiece.Serial2, SaleReturnDisposition.Damaged, 24m);
        using var changedReplay = await PostReturnAsync("changed-correction-payload", altered);
        changedReplay.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await GoodsAsync()).ShouldBe(beforeReturn + 1);
        (await db.ProductUnits.IgnoreQueryFilters().Where(row => row.Id == secondPiece.Id).Select(row => row.Status).SingleAsync(Token))
            .ShouldBe(ProductUnitStatus.Defective);
        var effects = await db.WebRefundDues.IgnoreQueryFilters().Where(row => row.OrderId == saleId)
            .OrderBy(row => row.Id).Select(row => new { row.Id, row.CorrectionId, row.DueAmount }).ToArrayAsync(Token);
        effects.Select(row => row.DueAmount).ShouldBe(new[] { 35m, 45m });
        effects.Select(row => row.CorrectionId).ShouldBe(new long?[] { firstPosted.Id, secondPosted.Id });
        (await db.WebPriceReturns.IgnoreQueryFilters().Where(row => row.PriceLineId == lineInfo.PriceLineId)
            .Select(row => row.Quantity).ToArrayAsync(Token)).ShouldBe(new[] { 1, 1 });
        var finalOrder = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{completed.Order.Id}", OrderJson, Token))!;
        finalOrder.Shipment!.Status.ShouldBe(ShippingStatus.Delivered);
        finalOrder.Payments!.RefundDue.ShouldBe(80m);
        finalOrder.Payments.Applied.ShouldBe(0m);
        (await admin.GetFromJsonAsync<WebReturnDetails[]>(returnRoute, OrderJson, Token))!
            .Select(row => row.Id).ShouldBe(new[] { firstPosted.Id, secondPosted.Id });

        var refundDrawer = new MoneyAccount
        {
            BranchId = branch.Id, Kind = AccountKind.Drawer, TerminalId = terminal.Id, Name = "Refund drawer",
        };
        var emptyWallet = new MoneyAccount
        {
            BranchId = branch.Id, Kind = AccountKind.Wallet, PaymentMethodId = wallet.PaymentMethodId,
            WalletKey = "empty-refund-wallet", Name = "Empty refund wallet",
        };
        var closedShift = Shift.Open(branch.Id, terminal.Id, staff.Id, Factory.Clock.UtcNow, 0m);
        closedShift.Close(staff.Id, Factory.Clock.UtcNow, 0m, 0m);
        db.AddRange(refundDrawer, emptyWallet, closedShift);
        await db.SaveChangesAsync(Token);

        async Task<HttpResponseMessage> PayRefundAsync(long dueId, string key, PayWebRefundRequest request)
        {
            SetAdminKey(key);
            return await admin.PostAsJsonAsync($"/api/v1/web-admin/refunds/{dueId}/pay", request, Token);
        }

        long dueId = effects[0].Id;
        using var insufficientWallet = await PayRefundAsync(dueId, "refund-empty-wallet",
            new() { PaymentKey = Guid.NewGuid(), AccountId = emptyWallet.Id, Amount = 15m, Reference = "empty-test" });
        insufficientWallet.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var closedShiftRefund = await PayRefundAsync(dueId, "refund-closed-drawer",
            new() { PaymentKey = Guid.NewGuid(), AccountId = refundDrawer.Id, ShiftId = closedShift.Id, Amount = 20m, Reference = "closed-test" });
        closedShiftRefund.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await db.WebRefundPayments.IgnoreQueryFilters().AnyAsync(row => row.DueId == dueId, Token)).ShouldBeFalse();

        var walletPayment = new PayWebRefundRequest
        {
            PaymentKey = Guid.NewGuid(), AccountId = wallet.Id, Amount = 15m, Reference = "REFUND-WALLET-001",
        };
        using var walletRefund = await PayRefundAsync(dueId, "web-wallet-refund", walletPayment);
        walletRefund.StatusCode.ShouldBe(HttpStatusCode.OK);
        var walletRefundResult = (await walletRefund.Content.ReadFromJsonAsync<WebRefundPaymentDetails>(OrderJson, Token))!;
        using var retryWalletRefund = await PayRefundAsync(dueId, "web-wallet-refund-retry", walletPayment);
        retryWalletRefund.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await retryWalletRefund.Content.ReadFromJsonAsync<WebRefundPaymentDetails>(OrderJson, Token))!.Id.ShouldBe(walletRefundResult.Id);

        SetAdminKey("fund-refund-drawer");
        using var fundDrawer = await admin.PostAsJsonAsync("/api/v1/cashbox/deposits",
            new { accountId = refundDrawer.Id, shiftId = shift.Id, amount = 20m, reason = "Fund refund drawer" }, Token);
        fundDrawer.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var drawerRefund = await PayRefundAsync(dueId, "web-drawer-refund", new()
        {
            PaymentKey = Guid.NewGuid(), AccountId = refundDrawer.Id, ShiftId = shift.Id, Amount = 20m, Reference = "REFUND-DRAWER-001",
        });
        drawerRefund.StatusCode.ShouldBe(HttpStatusCode.OK);
        var drawerRefundResult = (await drawerRefund.Content.ReadFromJsonAsync<WebRefundPaymentDetails>(OrderJson, Token))!;
        using var exceededRefund = await PayRefundAsync(dueId, "web-refund-over-limit",
            new() { PaymentKey = Guid.NewGuid(), AccountId = wallet.Id, Amount = 1m, Reference = "over-limit" });
        exceededRefund.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var cashReversal = new { reason = "An ordinary cashbox reversal must be denied" };
        SetAdminKey("reverse-web-refund-via-cashbox");
        using var prohibitedReversal = await admin.PostAsJsonAsync(
            $"/api/v1/cashbox/transactions/{walletRefundResult.MoneyTransactionId}/reverse", cashReversal, Token);
        prohibitedReversal.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        long[] paymentIds = [walletRefundResult.MoneyTransactionId, drawerRefundResult.MoneyTransactionId];
        var refundEntries = await (from line in db.MoneyEntries.IgnoreQueryFilters()
                                   join transaction in db.MoneyTransactions.IgnoreQueryFilters() on line.TransactionId equals transaction.Id
                                   where paymentIds.Contains(line.TransactionId)
                                   orderby line.Id
                                   select new { line.SignedAmount, line.ShiftId, transaction.Kind }).ToArrayAsync(Token);
        refundEntries.Select(row => row.SignedAmount).ShouldBe(new[] { -15m, -20m });
        refundEntries.Select(row => row.ShiftId).ShouldBe(new long?[] { null, shift.Id });
        refundEntries.ShouldAllBe(row => row.Kind == MoneyTransactionKind.WebRefund);
        var refundHistory = (await admin.GetFromJsonAsync<WebRefundPaymentDetails[]>($"/api/v1/web-admin/refunds/{dueId}/payments", OrderJson, Token))!;
        refundHistory.Select(row => row.Id).ShouldBe(new[] { walletRefundResult.Id, drawerRefundResult.Id });
        var paidOrder = (await guest.GetFromJsonAsync<WebOrderDetails>(orders + $"/{completed.Order.Id}", OrderJson, Token))!;
        paidOrder.Payments!.RefundDue.ShouldBe(80m);
        paidOrder.Payments.RefundPaid.ShouldBe(35m);
        paidOrder.Payments.RefundRemaining.ShouldBe(45m);

        var receivedProducts = await guest.GetFromJsonAsync<int[]>(orders + $"/{deliverable.Id}/review-products", Token);
        receivedProducts!.ShouldBe(new[] { productId });
        using var fullyReturned = await guest.PostAsJsonAsync(orders + $"/{completed.Order.Id}/reviews",
            new { productId, stars = 5 }, Token);
        fullyReturned.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var ownerGrant = await guest.PostAsync(orders + $"/{deliverable.Id}/tracking-grant", null, Token);
        ownerGrant.StatusCode.ShouldBe(HttpStatusCode.OK);
        var trackingGrant = (await ownerGrant.Content.ReadFromJsonAsync<WebOrderGrant>(Token))!;
        using var reviewVisitor = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var bareTracking = await reviewVisitor.GetAsync(orders + $"/{deliverable.Id}/tracking", Token);
        bareTracking.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        reviewVisitor.DefaultRequestHeaders.Add("X-Order-Grant", trackingGrant.Token);
        var restricted = (await reviewVisitor.GetFromJsonAsync<WebGuestTracking>(orders + $"/{deliverable.Id}/tracking", OrderJson, Token))!;
        restricted.Shipment!.Status.ShouldBe(ShippingStatus.Delivered);

        var productReviewBody = new { productId, stars = 5, comment = PlainTextFixture };
        using var writtenReview = await reviewVisitor.PostAsJsonAsync(reviewPath, productReviewBody, Token);
        await AssertPlainJsonAsync(writtenReview);
        var productReview = (await writtenReview.Content.ReadFromJsonAsync<PublicWebReview>(Token))!;
        productReview.Comment.ShouldBe(PlainTextFixture);

        using var staffGrantResponse = await admin.PostAsync($"/api/v1/web-admin/orders/{deliveryId}/review-grant", null, Token);
        staffGrantResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        var staffGrant = (await staffGrantResponse.Content.ReadFromJsonAsync<WebOrderGrant>(Token))!;
        reviewVisitor.DefaultRequestHeaders.Remove("X-Order-Grant");
        reviewVisitor.DefaultRequestHeaders.Add("X-Order-Grant", staffGrant.Token);
        using var trackingDenied = await reviewVisitor.GetAsync(orders + $"/{deliverable.Id}/tracking", Token);
        trackingDenied.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var wrongOrderReview = await reviewVisitor.PostAsJsonAsync(orders + $"/{completed.Order.Id}/reviews", productReviewBody, Token);
        wrongOrderReview.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var replayReview = await reviewVisitor.PostAsJsonAsync(reviewPath, productReviewBody, Token);
        replayReview.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await replayReview.Content.ReadFromJsonAsync<PublicWebReview>(Token))!.Id.ShouldBe(productReview.Id);

        async Task<TestReviewPhoneDelivery> CaptureOrderCodeAsync(Guid publicId)
        {
            var captured = new TestReviewPhoneDelivery();
            await using var phoneScope = CreateScope();
            var scopeBinding = phoneScope.ServiceProvider.GetRequiredService<WebCatalogScope>();
            (await scopeBinding.PublicAsync(Token)).IsSuccess.ShouldBeTrue();
            var phoneAccess = ActivatorUtilities.CreateInstance<WebReviewAccess>(phoneScope.ServiceProvider, captured);
            await phoneAccess.RequestCodeAsync(branch.Id, publicId, Token);
            return captured;
        }

        var phoneDelivery = await CaptureOrderCodeAsync(deliverable.Id);
        phoneDelivery.Phone.ShouldBe("+201012345678");
        using var knownRecovery = await reviewVisitor.PostAsync(orders + $"/{deliverable.Id}/request-code", null, Token);
        using var unknownRecovery = await reviewVisitor.PostAsync(orders + $"/{Guid.NewGuid()}/request-code", null, Token);
        knownRecovery.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        unknownRecovery.StatusCode.ShouldBe(HttpStatusCode.Accepted);
        (await knownRecovery.Content.ReadAsStringAsync(Token)).ShouldBe(await unknownRecovery.Content.ReadAsStringAsync(Token));

        var wrongCode = phoneDelivery.Code == "000000" ? "111111" : "000000";
        using var invalidCode = await reviewVisitor.PostAsJsonAsync(orders + $"/{deliverable.Id}/verify-code", new { code = wrongCode }, Token);
        invalidCode.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        var codeRequest = new { code = phoneDelivery.Code };
        using var verifiedPhone = await reviewVisitor.PostAsJsonAsync(orders + $"/{deliverable.Id}/verify-code", codeRequest, Token);
        verifiedPhone.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var reusedCode = await reviewVisitor.PostAsJsonAsync(orders + $"/{deliverable.Id}/verify-code", codeRequest, Token);
        reusedCode.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        reviewVisitor.DefaultRequestHeaders.Remove("X-Order-Grant");
        reviewVisitor.DefaultRequestHeaders.Add("X-Order-Grant", (await verifiedPhone.Content.ReadFromJsonAsync<WebOrderGrant>(Token))!.Token);
        using var storeReview = await reviewVisitor.PostAsJsonAsync(reviewPath, new { stars = 4, serviceStars = 5, deliveryStars = 4 }, Token);
        storeReview.StatusCode.ShouldBe(HttpStatusCode.OK);

        const string publicReviews = "/api/v1/store/products/cart-phone/reviews";
        using var visibleResponse = await reviewVisitor.GetAsync(publicReviews, Token);
        await AssertPlainJsonAsync(visibleResponse);
        var visible = (await visibleResponse.Content.ReadFromJsonAsync<WebReviewPage>(Token))!;
        visible.Items.ShouldHaveSingleItem().Comment.ShouldBe(PlainTextFixture);
        visible.Count.ShouldBe(1);
        visible.Average.ShouldBe(5m);
        SetAdminKey("hide-web-product-review");
        using var hiddenReview = await admin.PostAsJsonAsync($"/api/v1/web-admin/reviews/{productReview.Id}/hide",
            new { reason = "Moderation test" }, Token);
        hiddenReview.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await reviewVisitor.GetFromJsonAsync<WebReviewPage>(publicReviews, Token))!.Count.ShouldBe(0);
        (await db.WebReviews.IgnoreQueryFilters().SingleAsync(row => row.Id == productReview.Id, Token))
            .Reason.ShouldBe("Moderation test");

        const string webReports = "/api/v1/web-admin/reports";
        var summary = (await admin.GetFromJsonAsync<WebStoreReport>(webReports + "/summary", OrderJson, Token))!;
        summary.Trading.Delivered.Units.ShouldBe(6L);
        summary.Trading.Delivered.GoodsAmount.ShouldBe(120m);
        summary.Trading.Returned.Units.ShouldBe(2L);
        summary.Trading.NetGoodsSales.ShouldBe(80m);
        summary.Trading.DeliveryFees.ShouldBe(200m);
        summary.Trading.DeliveryRefunds.ShouldBe(40m);
        summary.Trading.RecoveredRefusalCharges.ShouldBe(45m);
        summary.Trading.CarrierCosts.ShouldBe(245m);
        summary.Trading.CodConfirmed.ShouldBe(185m);
        summary.Staged.Units.ShouldBe(0L);
        summary.InTransit.Units.ShouldBe(0L);
        summary.Refunds.Payments.ShouldBe(35m);
        summary.Refunds.AppliedToRefusals.ShouldBe(10m);
        var movements = (await admin.GetFromJsonAsync<Elmahata.Application.Common.PagedResult<WebShipmentMovement>>(
            webReports + "/movement?pageSize=100", OrderJson, Token))!;
        movements.Items.ShouldContain(row => row.OrderNumber == completed.Order.Number && row.DeliveredAtUtc != null);
        movements.Items.ShouldContain(row => row.OrderNumber == refusedOrder.Order.Number && row.ReturnedAtUtc != null);
        movements.Items.ShouldNotContain(row => row.ShipmentNumber == cashierParcel.Number);
        var returnsReport = (await admin.GetFromJsonAsync<Elmahata.Application.Common.PagedResult<WebReturnMovement>>(
            webReports + "/returns", OrderJson, Token))!;
        returnsReport.TotalCount.ShouldBe(2);
        returnsReport.Items.Sum(row => row.GoodsRefund + row.DeliveryFeeRefund).ShouldBe(80m);

        var dashboard = (await admin.GetFromJsonAsync<WebDashboardDetails>("/api/v1/web-admin/dashboard", OrderJson, Token))!;
        dashboard.Summary.ShouldNotBeNull();
        dashboard.Summary!.OpenRefunds.ShouldBeGreaterThan(0);
        dashboard.Summary.UnresolvedRefusals.ShouldBe(0);

        var finance = (await admin.GetFromJsonAsync<Elmahata.Application.Finance.FinanceProfitReport>(
            "/api/v1/reports/finance/profit", OrderJson, Token))!;
        finance.Web!.NetGoodsSales.ShouldBe(summary.Trading.NetGoodsSales);
        finance.Shipping!.RefundedDeliveryFees.ShouldBe(40m);
        finance.Shipping.RefusalCharges.ShouldBe(45m);
        await WebStoreRehearsalTests.AssertReconciledAsync(db, Token);

        Factory.Clock.Advance(TimeSpan.FromHours(1).Add(TimeSpan.FromSeconds(1)));
        using var expiredTracking = await reviewVisitor.GetAsync(orders + $"/{deliverable.Id}/tracking", Token);
        expiredTracking.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        reviewVisitor.DefaultRequestHeaders.Remove("X-Order-Grant");
        reviewVisitor.DefaultRequestHeaders.Add("X-Order-Grant", trackingGrant.Token);
        using var stillValidTracking = await reviewVisitor.GetAsync(orders + $"/{deliverable.Id}/tracking", Token);
        stillValidTracking.StatusCode.ShouldBe(HttpStatusCode.OK);
        await UseTokenAsync(admin, staff);
        SetAdminKey("revoke-review-access");
        using var revoke = await admin.PostAsync($"/api/v1/web-admin/orders/{deliveryId}/revoke-guest-access", null, Token);
        revoke.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        using var revokedTracking = await reviewVisitor.GetAsync(orders + $"/{deliverable.Id}/tracking", Token);
        revokedTracking.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var sessionDetails = await guest.GetAsync(orders + $"/{deliverable.Id}", Token);
        sessionDetails.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    private sealed class TestReviewPhoneDelivery : ICustomerProofDelivery
    {
        public string Phone { get; private set; } = string.Empty;
        public string Code { get; private set; } = string.Empty;

        public Task SendEmailAsync(string email, string purpose, string token, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Unexpected email delivery.");

        public Task SendPhoneAsync(string phone, string token, CancellationToken cancellationToken)
        {
            Phone = phone;
            Code = token;
            return Task.CompletedTask;
        }
    }
}
