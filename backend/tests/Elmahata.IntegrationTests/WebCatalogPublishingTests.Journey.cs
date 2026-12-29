using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Elmahata.Application.Common;
using Elmahata.Application.Purchasing;
using Elmahata.Application.Sales;
using Elmahata.Application.WebStore;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Promotions;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Suppliers;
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
    [Fact]
    public async Task Purchased_last_unit_with_account_coupon_blocks_guest_and_cashier_and_fulfills_once()
    {
        await SeedAsync();
        int branch = await EnableStoreAsync();
        var owner = await ReadyOwnerAsync();
        var operatorUser = await AddStaffAsync(UserType.WebStaff);
        var cashier = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        using var admin = Factory.CreateClient();
        using var shopOperator = Factory.CreateClient();
        using var pos = Factory.CreateClient();
        await UseTokenAsync(admin, owner);
        await UseTokenAsync(shopOperator, operatorUser);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var assignedCashier = await db.Users.SingleAsync(row => row.Id == cashier.Id, Token);
        assignedCashier.BranchId = branch;
        await db.SaveChangesAsync(Token);
        await UseTokenAsync(pos, assignedCashier);
        var purchased = await PurchaseJourneyItemAsync(admin, db, branch, "Last phone");
        var category = await CreateCategoryAsync(admin, "last-phones");
        var alternative = await PurchaseJourneyItemAsync(admin, db, branch, "Other phone", "journey-control-purchase");
        var unsoldListing = await CreatePublishedAsync(admin, new WebListingRequest
        {
            ProductId = alternative.ProductId, CategoryId = category.Id, Slug = "other-phone",
            Title = "Other phone", VariantIds = [alternative.Id],
        });
        var listing = await CreatePublishedAsync(admin, new WebListingRequest
        {
            ProductId = purchased.ProductId, CategoryId = category.Id, Slug = "last-phone",
            Title = "Last phone", VariantIds = [purchased.Id],
        });
        long option = listing.Variants.Single().ListingVariantId;

        var governorate = await db.Governorates.FirstAsync(row => row.IsActive, Token);
        var company = new ShippingCompany { Name = "Journey carrier", NormalizedName = "JOURNEY CARRIER" };
        var terminal = new Terminal { BranchId = branch, Name = "Journey POS", MachineKey = "journey-pos" };
        var coupon = new Coupon { NormalizedCode = "LAST-5", Status = CampaignStatus.Enabled };
        db.AddRange(company, terminal, coupon);
        await db.SaveChangesAsync(Token);
        var now = Factory.Clock.UtcNow;
        db.AddRange(Shift.Open(branch, terminal.Id, cashier.Id, now, 0m),
            new WebDeliveryRoute { BranchId = branch, GovernorateId = governorate.Id, CompanyId = company.Id, IsActive = true },
            new ShippingRate
            {
                CompanyId = company.Id, GovernorateId = governorate.Id, Amount = 25m,
                CreatedById = owner.Id, CreatedAtUtc = now, EffectiveFromUtc = now,
            },
            new CouponVersion
            {
                CouponId = coupon.Id, VersionNo = 1, CreatedById = owner.Id, CreatedAtUtc = now,
                PublishedAtUtc = now, StartsAtUtc = now, EndsAtUtc = now.AddHours(1),
                Audience = CouponAudience.AllAccounts, Mode = SaleDiscountMode.Amount, Value = 5m, MaxUsers = 1,
            });
        await db.SaveChangesAsync(Token);

        using var account = Factory.CreateClient();
        account.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await CreateCartCustomerAsync("journey-account", "+201012345678"));
        account.DefaultRequestHeaders.Add("X-Client-Type", "web");
        using var guest = Factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        using var cookie = await guest.GetAsync(CartRoute, Token);
        await ExpectJourneyStatusAsync(cookie, HttpStatusCode.OK);
        guest.DefaultRequestHeaders.Add("Cookie", cookie.Headers.GetValues("Set-Cookie")
            .Single(value => value.StartsWith("elmahata_store_guest=")).Split(';')[0]);
        guest.DefaultRequestHeaders.Add("X-Client-Type", "web");

        var guestQuote = await QuoteAsync(guest, null);
        var accountQuote = await QuoteAsync(account, coupon.NormalizedCode);
        guestQuote.Total.ShouldBe(45m);
        accountQuote.Total.ShouldBe(40m);
        accountQuote.Lines.ShouldHaveSingleItem().CouponDiscount.ShouldBe(5m);

        const string orders = "/api/v1/store/orders";
        using var placed = await PostJourneyAsync(account, orders, "journey-account-order", new { quoteId = accountQuote.Id });
        await ExpectJourneyStatusAsync(placed, HttpStatusCode.Created);
        var order = (await placed.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token)).ShouldNotBeNull();
        using var hidden = await guest.GetAsync(orders + $"/{order.Id}", Token);
        await ExpectJourneyStatusAsync(hidden, HttpStatusCode.NotFound);

        int cash = await db.PaymentMethods.Where(row => row.Kind == PaymentMethodKind.Cash).Select(row => row.Id).SingleAsync(Token);
        var cashierRequest = new PostSaleRequest
        {
            MachineKey = terminal.MachineKey, ExpectedTotal = 20m,
            Lines = [new() { VariantId = purchased.Id, Quantity = 1, ExpectedCatalogUnitPrice = 20m }],
            Payments = [new() { PaymentMethodId = cash, Amount = 20m }],
        };
        var blocked = await Task.WhenAll(
            PostJourneyAsync(guest, orders, "journey-guest-order", new { quoteId = guestQuote.Id }),
            PostJourneyAsync(pos, "/api/v1/sale-invoices", "journey-cashier-sale", cashierRequest));
        using var blockedGuest = blocked[0];
        using var blockedCashier = blocked[1];
        await ExpectJourneyStatusAsync(blockedGuest, HttpStatusCode.Conflict);
        await ExpectJourneyStatusAsync(blockedCashier, HttpStatusCode.Conflict);
        (await blockedCashier.Content.ReadAsStringAsync(Token)).ShouldContain("insufficient_stock");
        var held = await db.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.VariantId == purchased.Id, Token);
        held.Quantity.ShouldBe(1);
        held.ReservedQuantity.ShouldBe(1);
        (await db.WebOrders.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await db.SaleInvoices.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.ShippingOrders.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        long orderKey = await db.WebOrders.IgnoreQueryFilters().Select(row => row.Id).SingleAsync(Token);
        string confirm = $"/api/v1/web-admin/orders/{orderKey}/confirm";
        using var forbidden = await PostJourneyAsync(shopOperator, confirm, "journey-no-permission", new { });
        await ExpectJourneyStatusAsync(forbidden, HttpStatusCode.Forbidden);
        await SetPermissionAsync(operatorUser.Id, "WebOrders.Approve", PermissionEffect.Allow);

        var confirmations = await Task.WhenAll(
            PostJourneyAsync(shopOperator, confirm, "journey-confirm", new { }),
            PostJourneyAsync(shopOperator, confirm, "journey-confirm", new { }));
        using var fulfilled = confirmations[0];
        using var replayed = confirmations[1];
        await ExpectJourneyStatusAsync(fulfilled, HttpStatusCode.OK);
        await ExpectJourneyStatusAsync(replayed, HttpStatusCode.OK);
        var shipment = (await fulfilled.Content.ReadFromJsonAsync<WebFulfillmentResult>(OrderJson, Token)).ShouldNotBeNull()
            .Shipment.ShouldNotBeNull();
        (await replayed.Content.ReadFromJsonAsync<WebFulfillmentResult>(OrderJson, Token))!.Shipment!.Id.ShouldBe(shipment.Id);
        shipment.CodExpected.ShouldBe(40m);
        (await db.ShippingOrders.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await db.StockMovements.IgnoreQueryFilters().CountAsync(row => row.SourceType == DocumentType.WebOrder && row.SourceId == orderKey, Token))
            .ShouldBe(1);
        var sold = await db.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(row => row.VariantId == purchased.Id, Token);
        sold.Quantity.ShouldBe(0);
        sold.ReservedQuantity.ShouldBe(0);

        var shipmentPath = $"/api/v1/shipping-orders/{shipment.Id}";
        using var dispatch = await PostJourneyAsync(admin, shipmentPath + "/dispatch", "journey-dispatch", new { trackingNo = "LAST-ONE" });
        await ExpectJourneyStatusAsync(dispatch, HttpStatusCode.OK);

        const string bestSelling = PublicProducts + "?sort=BestSelling&salesDays=1";
        var beforeDelivery = (await guest.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(bestSelling, Token)).ShouldNotBeNull();
        beforeDelivery.Items.Select(item => item.Id).ShouldBe(new[] { unsoldListing.Id, listing.Id });

        using var delivery = await PostJourneyAsync(admin, shipmentPath + "/deliver", "journey-delivery", new { codCollected = 40m });
        await ExpectJourneyStatusAsync(delivery, HttpStatusCode.OK);
        var tracked = (await account.GetFromJsonAsync<WebOrderDetails>(orders + $"/{order.Id}", OrderJson, Token))!
            .Shipment.ShouldNotBeNull();
        tracked.Status.ShouldBe(ShippingStatus.Delivered);
        tracked.Number.ShouldBe(shipment.Number);

        var bestSellingFirst = (await guest.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            bestSelling + "&pageSize=1", Token)).ShouldNotBeNull();
        bestSellingFirst.TotalCount.ShouldBe(2);
        bestSellingFirst.Items.ShouldHaveSingleItem().Id.ShouldBe(listing.Id);
        var bestSellingSecond = (await guest.GetFromJsonAsync<PagedResult<WebCatalogProduct>>(
            bestSelling + "&pageSize=1&page=2", Token)).ShouldNotBeNull();
        bestSellingSecond.Items.ShouldHaveSingleItem().Id.ShouldBe(unsoldListing.Id);

        using var guestList = await guest.GetAsync(orders, Token);
        await ExpectJourneyStatusAsync(guestList, HttpStatusCode.Unauthorized);
        using var staffList = await admin.GetAsync(orders, Token);
        await ExpectJourneyStatusAsync(staffList, HttpStatusCode.Unauthorized);
        using var badPageSize = await account.GetAsync(orders + "?pageSize=101", Token);
        await ExpectJourneyStatusAsync(badPageSize, HttpStatusCode.BadRequest);

        // Supply stock for two further orders after the single-unit race assertions.
        await db.StockLevels.IgnoreQueryFilters().Where(row => row.BranchId == branch && row.VariantId == purchased.Id)
            .ExecuteUpdateAsync(set => set.SetProperty(row => row.Quantity, row => row.Quantity + 2), Token);
        var secondQuote = await QuoteAsync(account, null);
        using var secondPlaced = await PostJourneyAsync(account, orders, "journey-account-second", new { quoteId = secondQuote.Id });
        await ExpectJourneyStatusAsync(secondPlaced, HttpStatusCode.Created);
        var secondOrder = (await secondPlaced.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token)).ShouldNotBeNull();

        using var otherAccount = Factory.CreateClient();
        otherAccount.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            await CreateCartCustomerAsync("journey-other-account", "+201012345679"));
        otherAccount.DefaultRequestHeaders.Add("X-Client-Type", "web");
        var emptyOrders = await otherAccount.GetFromJsonAsync<WebOrderListPage>(orders, OrderJson, Token);
        emptyOrders.ShouldNotBeNull().Items.ShouldBeEmpty();

        var foreignQuote = await QuoteAsync(otherAccount, null);
        using var foreignPlaced = await PostJourneyAsync(otherAccount, orders, "journey-other-order", new { quoteId = foreignQuote.Id });
        await ExpectJourneyStatusAsync(foreignPlaced, HttpStatusCode.Created);
        var foreignOrder = (await foreignPlaced.Content.ReadFromJsonAsync<WebOrderDetails>(OrderJson, Token)).ShouldNotBeNull();

        using var firstPageResponse = await account.GetAsync(orders + "?pageSize=1", Token);
        await ExpectJourneyStatusAsync(firstPageResponse, HttpStatusCode.OK);
        firstPageResponse.Headers.CacheControl!.NoStore.ShouldBeTrue();
        var firstPage = (await firstPageResponse.Content.ReadFromJsonAsync<WebOrderListPage>(OrderJson, Token)).ShouldNotBeNull();
        firstPage.Items.ShouldHaveSingleItem().Id.ShouldBe(secondOrder.Id);
        firstPage.Items[0].Total.ShouldBe(secondOrder.Total);
        firstPage.NextBefore.ShouldBe(secondOrder.Id);

        var secondPage = (await account.GetFromJsonAsync<WebOrderListPage>(
            orders + $"?pageSize=1&before={firstPage.NextBefore}", OrderJson, Token)).ShouldNotBeNull();
        secondPage.Items.ShouldHaveSingleItem().Id.ShouldBe(order.Id);
        secondPage.Items[0].Total.ShouldBe(order.Total);
        secondPage.NextBefore.ShouldBeNull();

        using var foreignCursor = await account.GetAsync(orders + $"?before={foreignOrder.Id}", Token);
        await ExpectJourneyStatusAsync(foreignCursor, HttpStatusCode.NotFound);
        using var foreignOrderDetails = await account.GetAsync(orders + $"/{foreignOrder.Id}", Token);
        await ExpectJourneyStatusAsync(foreignOrderDetails, HttpStatusCode.NotFound);

        int otherBranch = await AddBranchAsync();
        var activeSettings = await db.WebStoreSettings.IgnoreQueryFilters().SingleAsync(row => row.BranchId == branch, Token);
        activeSettings.Enabled = false;
        await db.SaveChangesAsync(Token);
        db.WebStoreSettings.Add(new WebStoreSettings { BranchId = otherBranch, Enabled = true });
        await db.SaveChangesAsync(Token);

        var otherBranchOrders = (await account.GetFromJsonAsync<WebOrderListPage>(orders, OrderJson, Token)).ShouldNotBeNull();
        otherBranchOrders.Items.ShouldBeEmpty();
        using var wrongBranchCursor = await account.GetAsync(orders + $"?before={secondOrder.Id}", Token);
        await ExpectJourneyStatusAsync(wrongBranchCursor, HttpStatusCode.NotFound);

        async Task<WebCheckoutDetails> QuoteAsync(HttpClient client, string? code)
        {
            using var item = await client.PutAsJsonAsync(CartRoute + $"/items/{option}", new { quantity = 1 }, Token);
            await ExpectJourneyStatusAsync(item, HttpStatusCode.OK);
            var cart = (await item.Content.ReadFromJsonAsync<WebCartDetails>(Token)).ShouldNotBeNull();
            using var quote = await client.PostAsJsonAsync("/api/v1/store/checkout/quote", new
            {
                cartVersion = cart.Version, couponCode = code,
                address = new
                {
                    recipientName = "Recipient", phone = "01012345678", whatsApp = "01012345678",
                    governorateId = governorate.Id, city = "City", address = "Street",
                },
            }, Token);
            await ExpectJourneyStatusAsync(quote, HttpStatusCode.OK);
            return (await quote.Content.ReadFromJsonAsync<WebCheckoutDetails>(Token)).ShouldNotBeNull();
        }
    }

    private async Task<ProductVariant> PurchaseJourneyItemAsync(HttpClient client, AppDbContext db, int branch, string name,
        string idempotencyKey = "journey-purchase")
    {
        var product = new Product { Name = name, SearchText = name.ToUpperInvariant() };
        var supplier = new Supplier { Kind = SupplierKind.Company, Name = name + " supplier" };
        db.AddRange(product, supplier);
        await db.SaveChangesAsync(Token);
        var variant = Variant(product.Id, name);
        db.ProductVariants.Add(variant);
        await db.SaveChangesAsync(Token);
        using var purchase = await PostJourneyAsync(client, "/api/v1/purchase-invoices", idempotencyKey, new CreatePurchaseInvoiceRequest
        {
            BranchId = branch, SupplierId = supplier.Id,
            Lines = [new() { VariantId = variant.Id, Quantity = 1, UnitCost = 10m }],
        });
        await ExpectJourneyStatusAsync(purchase, HttpStatusCode.Created);
        return variant;
    }

    private static async Task<HttpResponseMessage> PostJourneyAsync(HttpClient client, string path, string key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, Token);
    }

    private static async Task ExpectJourneyStatusAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        if (response.StatusCode != expected)
        {
            response.StatusCode.ShouldBe(expected, await response.Content.ReadAsStringAsync(Token));
        }
    }
}
