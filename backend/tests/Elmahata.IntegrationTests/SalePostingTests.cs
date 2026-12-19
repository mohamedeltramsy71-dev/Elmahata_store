using System.Net;
using System.Net.Http.Json;
using Elmahata.Domain.Promotions;
using ClosedXML.Excel;
using Elmahata.Application.Sales;
using Elmahata.Application.Shipping;
using Elmahata.Application.Time;
using Elmahata.Domain.Branches;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Numbering;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shipping;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Suppliers;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class SalePostingTests : CatalogTestBase
{
    private const string Sales = "/api/v1/sale-invoices";

    public SalePostingTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Split_tender_leaves_only_the_debt_and_replay_does_not_post_again()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync(price: 1_000m);
        var request = new PostSaleRequest
        {
            MachineKey = setup.MachineKey,
            CustomerId = setup.CustomerId,
            ExpectedTotal = 1_000m,
            Lines = [Line(setup, 1_000m)],
            Payments =
            [
                new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = 300m },
                new PostSalePaymentRequest { PaymentMethodId = setup.Wallet, Amount = 200m, WalletReference = "wallet-ref" },
            ],
        };

        using var posted = await PostAsync(client, request, "split-tender");
        posted.StatusCode.ShouldBe(HttpStatusCode.Created);
        var outcome = await BodyAsync(posted);
        outcome.GetProperty("due").GetDecimal().ShouldBe(500m);
        outcome.GetProperty("paid").GetDecimal().ShouldBe(500m);
        long id = outcome.GetProperty("id").GetInt64();
        using var replay = await PostAsync(client, request, "split-tender");
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(id);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var invoice = await context.SaleInvoices.IgnoreQueryFilters().Include(item => item.Lines).SingleAsync(Token);
        var line = invoice.Lines.ShouldHaveSingleItem();
        line.CostAmount.ShouldBe(60.1234m);
        line.CostUnknown.ShouldBeFalse();

        var movement = await context.StockMovements.IgnoreQueryFilters().SingleAsync(Token);
        movement.SourceType.ShouldBe(DocumentType.SaleInvoice);
        movement.SourceId.ShouldBe(id);
        movement.SourceLineId.ShouldBe(line.Id);
        movement.ShiftId.ShouldBe(setup.ShiftId);
        movement.QuantityChange.ShouldBe(-1);

        var ledger = await context.CustomerEntries.IgnoreQueryFilters().OrderBy(entry => entry.Id).ToListAsync(Token);
        ledger.Select(entry => entry.SignedAmount).ShouldBe([1_000m, -300m, -200m]);
        ledger.Select(entry => entry.BalanceAfter).ShouldBe([1_000m, 700m, 500m]);
        (await context.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(500m);

        var receipts = await context.CustomerPayments.IgnoreQueryFilters().OrderBy(item => item.Id).ToListAsync(Token);
        receipts.Select(receipt => receipt.PaymentMethodKindSnapshot).ShouldBe([PaymentMethodKind.Cash, PaymentMethodKind.Wallet]);
        string originalName = receipts[1].PaymentMethodNameSnapshot;
        var wallet = await context.PaymentMethods.SingleAsync(method => method.Id == setup.Wallet, Token);
        wallet.Name = "Renamed wallet";
        await context.SaveChangesAsync(Token);

        using var readBack = await client.GetAsync(posted.Headers.Location, Token);
        readBack.EnsureSuccessStatusCode();
        (await BodyAsync(readBack)).GetProperty("payments")[1].GetProperty("paymentMethodName")
            .GetString().ShouldBe(originalName);

        using var profit = await client.GetAsync("/api/v1/reports/finance/profit", Token);
        profit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var amounts = await BodyAsync(profit);
        amounts.GetProperty("netGoodsSales").GetDecimal().ShouldBe(1_000m);
        amounts.GetProperty("knownCostOfGoods").GetDecimal().ShouldBe(60.1234m);
        amounts.GetProperty("grossProfit").GetDecimal().ShouldBe(939.88m);
        amounts.GetProperty("netProfit").GetDecimal().ShouldBe(939.88m);
    }

    [Fact]
    public async Task Finance_inventory_and_profit_report_missing_cost_without_valuing_it_at_zero()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(quantity: 3, reserved: 1);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cost = await db.VariantBranchCosts.IgnoreQueryFilters().SingleAsync(Token);
        db.VariantBranchCosts.Remove(cost);
        await db.SaveChangesAsync(Token);

        using var sale = await PostAsync(owner, AnonCash(setup, 100m), "unknown-cost-sale");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var profit = await owner.GetAsync("/api/v1/reports/finance/profit", Token);
        profit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var amounts = await BodyAsync(profit);
        amounts.GetProperty("netGoodsSales").GetDecimal().ShouldBe(100m);
        amounts.GetProperty("categoriesWithUnknownCost").GetInt32().ShouldBe(1);
        amounts.GetProperty("grossProfit").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        amounts.GetProperty("netProfit").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        using var excel = await owner.GetAsync("/api/v1/reports/finance/profit/export/xlsx", Token);
        excel.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var exported = new MemoryStream(await excel.Content.ReadAsByteArrayAsync(Token));
        using var workbook = new XLWorkbook(exported);
        var summary = workbook.Worksheet("الملخص");
        summary.RowsUsed().Single(r => r.Cell(1).GetString() == "صافي مبيعات البضاعة").Cell(2).GetValue<decimal>().ShouldBe(100m);
        summary.RowsUsed().Single(r => r.Cell(1).GetString() == "مجمل الربح").Cell(2).IsEmpty().ShouldBeTrue();
        summary.RowsUsed().Single(r => r.Cell(1).GetString() == "صافي الربح").Cell(2).IsEmpty().ShouldBeTrue();

        using var inventory = await owner.GetAsync("/api/v1/reports/finance/inventory", Token);
        inventory.StatusCode.ShouldBe(HttpStatusCode.OK);
        var goods = (await BodyAsync(inventory)).GetProperty("goods");
        goods.GetProperty("quantity").GetInt64().ShouldBe(2);
        goods.GetProperty("reservedQuantity").GetInt64().ShouldBe(1);
        goods.GetProperty("unknownCostQuantity").GetInt64().ShouldBe(2);
    }

    [Fact]
    public async Task Finance_balances_show_current_and_historical_credits_separately_from_debts()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var payable = new Supplier { Name = "Payable", Kind = SupplierKind.Company };
        var credit = new Supplier { Name = "Credit", Kind = SupplierKind.Company };
        db.Suppliers.AddRange(payable, credit);
        await db.SaveChangesAsync(Token);
        var now = Factory.Clock.UtcNow;
        db.SupplierBranchBalances.AddRange(
            new SupplierBranchBalance { BranchId = setup.BranchId, SupplierId = payable.Id, Balance = 70m, UpdatedAtUtc = now },
            new SupplierBranchBalance { BranchId = setup.BranchId, SupplierId = credit.Id, Balance = -30m, UpdatedAtUtc = now });
        db.SupplierEntries.AddRange(
            new SupplierEntry { BranchId = setup.BranchId, SupplierId = payable.Id, Type = SupplierEntryType.Adjustment,
                Amount = 100m, BalanceAfter = 100m, CreatedAtUtc = now.AddDays(-3) },
            new SupplierEntry { BranchId = setup.BranchId, SupplierId = payable.Id, Type = SupplierEntryType.Adjustment,
                Amount = -30m, BalanceAfter = 70m, CreatedAtUtc = now },
            new SupplierEntry { BranchId = setup.BranchId, SupplierId = credit.Id, Type = SupplierEntryType.Adjustment,
                Amount = -30m, BalanceAfter = -30m, CreatedAtUtc = now.AddDays(-3) });
        await db.SaveChangesAsync(Token);
        using var sale = await PostAsync(owner, new PostSaleRequest
        {
            MachineKey = setup.MachineKey, CustomerId = setup.CustomerId, ExpectedTotal = 100m, Lines = [Line(setup, 100m)], Payments = [],
        }, "open-debt");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);

        const string url = "/api/v1/reports/finance/balances";
        using var current = await owner.GetAsync(url, Token);
        current.StatusCode.ShouldBe(HttpStatusCode.OK);
        var positions = await BodyAsync(current);
        positions.GetProperty("customerReceivables").GetDecimal().ShouldBe(100m);
        positions.GetProperty("supplierPayables").GetDecimal().ShouldBe(70m);
        positions.GetProperty("supplierCredits").GetDecimal().ShouldBe(30m);

        var yesterday = new BusinessCalendar(Factory.Clock, dayStartHour: 0).Today.AddDays(-1);
        using var history = await owner.GetAsync($"{url}?asOf={yesterday:yyyy-MM-dd}", Token);
        history.StatusCode.ShouldBe(HttpStatusCode.OK);
        var prior = await BodyAsync(history);
        prior.GetProperty("customerReceivables").GetDecimal().ShouldBe(0m);
        prior.GetProperty("supplierPayables").GetDecimal().ShouldBe(100m);
        prior.GetProperty("supplierCredits").GetDecimal().ShouldBe(30m);
    }

    [Fact]
    public async Task Stale_price_returns_the_new_quote_and_the_anonymous_sale_can_be_reconfirmed()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        using var stale = await PostAsync(client, AnonCash(setup, 90m), "reprice");
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var quote = await BodyAsync(stale);
        quote.GetProperty("code").GetString().ShouldBe("sale_price_changed");
        quote.GetProperty("pricing").GetProperty("total").GetDecimal().ShouldBe(100m);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await context.SaleInvoices.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await context.StockLevels.IgnoreQueryFilters().SingleAsync(Token)).Quantity.ShouldBe(2);

        using var confirmed = await PostAsync(client, AnonCash(setup, 100m), "reprice");
        confirmed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var result = await BodyAsync(confirmed);
        result.GetProperty("due").GetDecimal().ShouldBe(0m);
        (await context.CustomerEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_changed_promotion_requires_confirmation_even_when_the_total_is_unchanged()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var actor = await db.Users.SingleAsync(user => user.UserType == UserType.Owner, Token);
        var now = Factory.Clock.UtcNow;

        async Task<Promotion> CampaignAsync(string name)
        {
            var promotion = new Promotion
            {
                Channel = PromotionChannel.Store, BranchId = setup.BranchId,
                Kind = PromotionKind.Product, Status = CampaignStatus.Enabled,
            };
            var version = new PromotionVersion
            {
                Promotion = promotion, VersionNo = 1, Name = name, CreatedAtUtc = now, CreatedById = actor.Id,
                StartsAtUtc = now, EndsAtUtc = now.AddMinutes(15), PublishedAtUtc = now, CustomerLimit = 1,
                DisplayPeriod = PromotionDisplayPeriod.Custom,
            };
            db.PromotionTargets.Add(new PromotionTarget
            {
                Version = version, VariantId = setup.VariantId, Mode = OfferPriceMode.FixedPrice, Value = 80m,
            });
            await db.SaveChangesAsync(Token);
            return promotion;
        }

        var original = await CampaignAsync("Original offer");
        using var preview = await owner.PostAsJsonAsync($"{Sales}/preview",
            new SalePreviewRequest { CustomerId = setup.CustomerId, Lines = [new SalePreviewLineRequest { VariantId = setup.VariantId, Quantity = 1 }] }, Token);
        preview.StatusCode.ShouldBe(HttpStatusCode.OK);
        var quoted = await BodyAsync(preview);
        quoted.GetProperty("total").GetDecimal().ShouldBe(80m);
        string fingerprint = quoted.GetProperty("quoteFingerprint").GetString()!;

        original.Status = CampaignStatus.Disabled;
        await db.SaveChangesAsync(Token);
        var replacement = await CampaignAsync("Replacement offer");
        PostSaleRequest Sale(string hash) => new()
        {
            MachineKey = setup.MachineKey, CustomerId = setup.CustomerId, Lines = [Line(setup, 100m)],
            ExpectedTotal = 80m, ExpectedQuoteFingerprint = hash,
        };
        using var stale = await PostAsync(owner, Sale(fingerprint), "promotion-quote");
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var refreshed = await BodyAsync(stale);
        refreshed.GetProperty("pricing").GetProperty("total").GetDecimal().ShouldBe(80m);
        (await db.BenefitUses.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();

        using var accepted = await PostAsync(owner, Sale(refreshed.GetProperty("quoteFingerprint").GetString()!), "promotion-quote");
        accepted.StatusCode.ShouldBe(HttpStatusCode.Created, await accepted.Content.ReadAsStringAsync(Token));
        long invoice = (await BodyAsync(accepted)).GetProperty("id").GetInt64();
        (await db.BenefitUses.IgnoreQueryFilters().SingleAsync(Token)).PromotionId.ShouldBe((long?)replacement.Id);
        using var receipt = await owner.GetAsync($"{Sales}/{invoice}/receipt", Token);
        var discount = (await BodyAsync(receipt)).GetProperty("lines")[0].GetProperty("discounts")[0];
        discount.GetProperty("title").GetString().ShouldBe("Replacement offer");
        discount.GetProperty("amount").GetDecimal().ShouldBe(20m);

        using var cancellation = new HttpRequestMessage(HttpMethod.Post, $"{Sales}/{invoice}/cancel")
        {
            Content = JsonContent.Create(new { setup.MachineKey, Reason = "Promotion return test" }),
        };
        cancellation.Headers.Add("Idempotency-Key", "promotion-cancellation");
        using var cancelled = await owner.SendAsync(cancellation, Token);
        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK, await cancelled.Content.ReadAsStringAsync(Token));
        db.ChangeTracker.Clear();
        (await db.BenefitUses.IgnoreQueryFilters().SingleAsync(Token)).Status.ShouldBe(BenefitStatus.Released);
    }

    [Fact]
    public async Task Delivery_and_serial_sale_keep_the_recipient_warranty_and_piece_cost()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync(serialTracked: true);
        var selection = await AddShippingPairAsync(client, "Serial carrier");
        var rate = await PublishShippingRateAsync(client, selection, 25m);
        using var inventory = await client.GetAsync("/api/v1/reports/finance/inventory", Token);
        inventory.StatusCode.ShouldBe(HttpStatusCode.OK);
        var goods = (await BodyAsync(inventory)).GetProperty("goods");
        goods.GetProperty("quantity").GetInt64().ShouldBe(1);
        goods.GetProperty("knownValue").GetDecimal().ShouldBe(74.2345m);
        long unitId = setup.UnitId ?? throw new InvalidOperationException("Expected serialized stock.");
        var request = new PostSaleRequest
        {
            MachineKey = setup.MachineKey,
            CustomerId = setup.CustomerId,
            ExpectedTotal = 125m,
            Delivery = new PostSaleDeliveryRequest
            {
                RecipientName = "Buyer", RecipientPhone = "01012345678", City = "Nasr City",
                Address = "Delivery Address",
                Shipping = new SaleShippingRateSelection
                {
                    CompanyId = selection.CompanyId, GovernorateId = selection.GovernorateId, ExpectedRateId = rate.Id,
                },
            },
            Lines = [new PostSaleLineRequest
            {
                VariantId = setup.VariantId, Quantity = 1, ExpectedCatalogUnitPrice = 100m, ProductUnitIds = [unitId],
            }],
        };
        using var posted = await PostAsync(client, request, "serial-delivery");
        posted.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var invoice = await context.SaleInvoices.IgnoreQueryFilters().Include(item => item.Lines)
            .ThenInclude(line => line.Units).SingleAsync(Token);
        var line = invoice.Lines.ShouldHaveSingleItem();
        var snapshot = line.Units.ShouldHaveSingleItem();
        var unit = await context.ProductUnits.IgnoreQueryFilters().SingleAsync(Token);

        invoice.DeliveryFee.ShouldBe(25m);
        invoice.ShippingRateId.ShouldBe(rate.Id);
        invoice.DueAtPosting.ShouldBe(125m);
        invoice.Address.ShouldBe("Delivery Address");
        invoice.CustomerPhoneSnapshot.ShouldBe("01012345678");
        line.CostAmount.ShouldBe(74.2345m);
        snapshot.UnitCost.ShouldBe(74.2345m);
        snapshot.NetAmount.ShouldBe(100m);
        snapshot.WarrantyEndsAtUtc.ShouldBe(invoice.PostedAtUtc.AddDays(30));
        unit.Status.ShouldBe(ProductUnitStatus.Sold);
        unit.SaleLineId.ShouldBe(line.Id);
        unit.WarrantyEndsAtUtc.ShouldBe(snapshot.WarrantyEndsAtUtc);
        using var profit = await client.GetAsync("/api/v1/reports/finance/profit", Token);
        profit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var totals = await BodyAsync(profit);
        totals.GetProperty("netGoodsSales").GetDecimal().ShouldBe(100m);
        totals.GetProperty("netDeliveryFees").GetDecimal().ShouldBe(25m);
        var shippingProfit = totals.GetProperty("shipping");
        shippingProfit.GetProperty("pendingDeliveryFees").GetDecimal().ShouldBe(25m);
        shippingProfit.GetProperty("recognizedDeliveryFees").GetDecimal().ShouldBe(0m);
        shippingProfit.GetProperty("netImpact").GetDecimal().ShouldBe(0m);
        using var aging = await client.GetAsync("/api/v1/reports/finance/balances", Token);
        aging.StatusCode.ShouldBe(HttpStatusCode.OK);
        var position = await BodyAsync(aging);
        position.GetProperty("customerReceivables").GetDecimal().ShouldBe(0m);
        position.GetProperty("delegatedCodOutstanding").GetDecimal().ShouldBe(125m);
        position.GetProperty("carrierReceivables").GetDecimal().ShouldBe(0m);
    }

    [Fact]
    public async Task Shipping_is_requoted_at_posting_and_prior_invoice_keeps_its_rate()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var pair = await AddShippingPairAsync(client, "Primary carrier");
        var other = await AddShippingPairAsync(client, "Other carrier");
        var firstRate = await PublishShippingRateAsync(client, pair, 25m);

        using var missing = await client.PostAsJsonAsync("/api/v1/shipping-rates/quote",
            new QuoteShippingRateRequest { BranchId = setup.BranchId, CompanyId = other.CompanyId, GovernorateId = pair.GovernorateId }, Token);
        missing.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        (await CodeAsync(missing)).ShouldBe("shipping_rate_unavailable");

        var otherRate = await PublishShippingRateAsync(client, other, 49m);
        using var quoted = await client.PostAsJsonAsync("/api/v1/shipping-rates/quote",
            new QuoteShippingRateRequest { BranchId = setup.BranchId, CompanyId = other.CompanyId, GovernorateId = pair.GovernorateId }, Token);
        quoted.StatusCode.ShouldBe(HttpStatusCode.OK);
        var otherQuote = (await quoted.Content.ReadFromJsonAsync<ShippingQuote>(Token)).ShouldNotBeNull();
        otherQuote.RateId.ShouldBe(otherRate.Id);
        otherQuote.BranchId.ShouldBe(setup.BranchId);

        using var draft = await client.PostAsJsonAsync(Sales + "/preview", new SalePreviewRequest
        {
            BranchId = setup.BranchId, CustomerId = setup.CustomerId, IsDelivery = true,
            Shipping = pair, DeliveryFee = 0.01m,
            Lines = [new SalePreviewLineRequest { VariantId = setup.VariantId, Quantity = 1 }],
        }, Token);
        draft.StatusCode.ShouldBe(HttpStatusCode.OK);
        var preview = await BodyAsync(draft);
        preview.GetProperty("deliveryFee").GetDecimal().ShouldBe(25m);
        preview.GetProperty("shipping").GetProperty("rateId").GetInt64().ShouldBe(firstRate.Id);

        using var posted = await PostAsync(client, Delivery(firstRate.Id, 125m), "shipping-first");
        posted.StatusCode.ShouldBe(HttpStatusCode.Created);
        var matchingPriceVersion = await PublishShippingRateAsync(client, pair, 25m);
        using var stale = await PostAsync(client, Delivery(firstRate.Id, 125m), "shipping-stale");
        stale.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var repriced = await BodyAsync(stale);
        repriced.GetProperty("shipping").GetProperty("rateId").GetInt64().ShouldBe(matchingPriceVersion.Id);
        repriced.GetProperty("pricing").GetProperty("total").GetDecimal().ShouldBe(125m);

        var newRate = await PublishShippingRateAsync(client, pair, 35m);
        using var changed = await PostAsync(client, Delivery(matchingPriceVersion.Id, 125m), "shipping-price-changed");
        changed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BodyAsync(changed)).GetProperty("pricing").GetProperty("total").GetDecimal().ShouldBe(135m);

        using var confirmed = await PostAsync(client, Delivery(newRate.Id, 135m), "shipping-accepted");
        confirmed.StatusCode.ShouldBe(HttpStatusCode.Created);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var invoices = await db.SaleInvoices.IgnoreQueryFilters().OrderBy(invoice => invoice.Id).ToListAsync(Token);
        invoices.Select(invoice => invoice.DeliveryFee).ShouldBe(new[] { 25m, 35m });
        invoices.Select(invoice => invoice.ShippingRateId).ShouldBe(new long?[] { firstRate.Id, newRate.Id });
        invoices.ShouldAllBe(invoice => invoice.Governorate == otherQuote.GovernorateName);

        PostSaleRequest Delivery(long expectedRateId, decimal expectedTotal) => new()
        {
            MachineKey = setup.MachineKey, CustomerId = setup.CustomerId, ExpectedTotal = expectedTotal,
            Lines = [Line(setup, 100m)],
            Delivery = new PostSaleDeliveryRequest
            {
                RecipientName = "Buyer", RecipientPhone = "01012345678", City = "Cairo",
                Address = "Delivery address", Governorate = "Untrusted", Fee = 0.01m,
                Shipping = new SaleShippingRateSelection
                {
                    CompanyId = pair.CompanyId, GovernorateId = pair.GovernorateId, ExpectedRateId = expectedRateId,
                },
            },
        };
    }

    [Fact]
    public async Task An_owner_can_sell_negative_with_a_reason_but_cannot_consume_reserved_goods()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync(quantity: 1, reserved: 1);
        using var refused = await PostAsync(client, AnonCash(setup, 100m, quantity: 2, reason: "Approved"), "override");
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var level = await context.StockLevels.IgnoreQueryFilters().SingleAsync(Token);
        level.Quantity.ShouldBe(1);
        level.ReservedQuantity.ShouldBe(1);
        level.ReservedQuantity = 0;
        await context.SaveChangesAsync(Token);

        using var accepted = await PostAsync(client, AnonCash(setup, 100m, quantity: 2, reason: "Approved"), "override");
        accepted.StatusCode.ShouldBe(HttpStatusCode.Created);
        var movement = await context.StockMovements.IgnoreQueryFilters().SingleAsync(Token);
        movement.IsNegativeOverride.ShouldBeTrue();
        movement.QuantityAfter.ShouldBe(-1);
        movement.Reason.ShouldBe("Approved");
    }

    [Fact]
    public async Task A_failure_assigning_a_receipt_number_rolls_back_the_sale_and_stock()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await context.DocumentSequences.Where(sequence => sequence.BranchId == setup.BranchId
            && sequence.DocType == DocumentType.CustomerPayment).ExecuteDeleteAsync(Token);

        using var response = await PostAsync(client, AnonCash(setup, 100m), "rollback");
        response.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);

        (await context.SaleInvoices.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await context.StockMovements.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await context.CustomerPayments.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await context.StockLevels.IgnoreQueryFilters().SingleAsync(Token)).Quantity.ShouldBe(2);
        var next = await context.DocumentSequences.SingleAsync(sequence => sequence.BranchId == setup.BranchId
            && sequence.DocType == DocumentType.SaleInvoice, Token);
        next.LastNumber.ShouldBe(0L);
    }

    [Fact]
    public async Task Two_open_shifts_cannot_sell_the_last_piece_twice()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(quantity: 1);
        var staff = await AddStaffAsync(UserType.DesktopStaff, isCashier: true);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var cashier = await context.Users.SingleAsync(user => user.Id == staff.Id, Token);
        cashier.BranchId = setup.BranchId;
        var other = await AddShiftAsync(context, setup.BranchId, cashier.Id, "other-terminal");
        using var otherClient = ClientOf(cashier);

        var first = PostAsync(owner, AnonCash(setup, 100m), "last-owner");
        var second = PostAsync(otherClient, AnonCash(setup with { MachineKey = "other-terminal", ShiftId = other.Id }, 100m), "last-cashier");
        await Task.WhenAll(first, second);
        using var one = await first;
        using var two = await second;

        new[] { one.StatusCode, two.StatusCode }.ShouldBe(
            new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, ignoreOrder: true);
        (await context.SaleInvoices.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await context.CustomerPayments.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await context.StockLevels.IgnoreQueryFilters().AsNoTracking().SingleAsync(Token)).Quantity.ShouldBe(0);
    }

    [Fact]
    public async Task Invoice_reads_and_downloads_use_the_same_filters_and_original_sale_values()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        const string barcode = "SALE-REPORT-01";
        db.ProductCodes.Add(new ProductCode { VariantId = setup.VariantId, Code = barcode, CodeType = ProductCodeType.Barcode });
        await db.SaveChangesAsync(Token);

        var sale = AnonCash(setup, 100m);
        using var posted = await PostAsync(client, new PostSaleRequest
        {
            MachineKey = sale.MachineKey, CustomerId = setup.CustomerId, ExpectedTotal = sale.ExpectedTotal,
            Lines = sale.Lines, Payments = sale.Payments,
        }, "sale-to-report");
        posted.StatusCode.ShouldBe(HttpStatusCode.Created);
        var original = await BodyAsync(posted);
        long id = original.GetProperty("id").GetInt64();
        string number = original.GetProperty("number").GetString()!;
        var utc = original.GetProperty("postedAtUtc").GetDateTime();

        var variant = await db.ProductVariants.Include(item => item.Product).SingleAsync(item => item.Id == setup.VariantId, Token);
        variant.Product.Name = "Renamed";
        variant.Product.WarrantyDays = 5;
        variant.SalePrice = 120m;
        await db.SaveChangesAsync(Token);

        using var another = await PostAsync(client, AnonCash(setup, 120m), "sale-not-in-report");
        another.StatusCode.ShouldBe(HttpStatusCode.Created);
        string filters = $"?from={utc.AddDays(-1):yyyy-MM-dd}&to={utc.AddDays(1):yyyy-MM-dd}"
            + $"&barcode={barcode}&phone=01012345678&paymentKind=Cash";
        using var list = await client.GetAsync(Sales + filters + "&page=2&pageSize=1", Token);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await BodyAsync(list);
        var page = result.GetProperty("invoices");
        page.GetProperty("totalCount").GetInt32().ShouldBe(1);
        page.GetProperty("items").GetArrayLength().ShouldBe(0);
        result.GetProperty("payments")[0].GetProperty("amount").GetDecimal().ShouldBe(100m);

        using var excel = await client.GetAsync(Sales + "/export/xlsx" + filters, Token);
        excel.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var stream = await excel.Content.ReadAsStreamAsync(Token);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        sheet.LastRowUsed()!.RowNumber().ShouldBe(2);
        sheet.Cell(2, 1).GetString().ShouldBe(number);
        sheet.Cell(2, 8).GetValue<decimal>().ShouldBe(100m);

        using var pdf = await client.GetAsync(Sales + "/export/pdf" + filters, Token);
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType?.MediaType.ShouldBe("application/pdf");
        var pdfBytes = await pdf.Content.ReadAsByteArrayAsync(Token);
        pdfBytes.AsSpan().StartsWith("%PDF-"u8).ShouldBeTrue();

        using var receipt = await client.GetAsync($"{Sales}/{id}/receipt", Token);
        receipt.StatusCode.ShouldBe(HttpStatusCode.OK);
        var receiptBody = await BodyAsync(receipt);
        receiptBody.GetProperty("total").GetDecimal().ShouldBe(100m);
        receiptBody.GetProperty("lines")[0].GetProperty("productName").GetString().ShouldBe("Item");
        receiptBody.GetProperty("print").GetProperty("profile").GetProperty("isDefault").GetBoolean().ShouldBeTrue();

        using var warranty = await client.GetAsync($"{Sales}/{id}/warranty", Token);
        warranty.StatusCode.ShouldBe(HttpStatusCode.OK);
        var warrantyLine = (await BodyAsync(warranty)).GetProperty("lines")[0];
        warrantyLine.GetProperty("warrantyDays").GetInt32().ShouldBe(30);
        warrantyLine.GetProperty("warrantyEndsAtUtc").GetDateTime().ShouldBe(utc.AddDays(30));

        using var share = await client.GetAsync($"{Sales}/{id}/receipt/pdf", Token);
        share.StatusCode.ShouldBe(HttpStatusCode.OK);
        var shareBytes = await share.Content.ReadAsByteArrayAsync(Token);
        shareBytes.AsSpan().StartsWith("%PDF-"u8).ShouldBeTrue();
        (await db.SaleInvoices.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
        (await db.CustomerPayments.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
    }

    [Fact]
    public async Task Invoice_actions_enforce_branch_scope_and_do_not_grant_export_or_cost_with_view()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        using var posted = await PostAsync(owner, AnonCash(setup, 100m), "branch-sale");
        posted.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(posted)).GetProperty("id").GetInt64();

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var otherBranch = new Branch { Name = "Other sales branch" };
        db.Branches.Add(otherBranch);
        await db.SaveChangesAsync(Token);

        var local = await StaffAsync(setup.BranchId);
        await SetPermissionAsync(local.Id, "Invoices.View", PermissionEffect.Allow);
        await SetPermissionAsync(local.Id, "Reports.View", PermissionEffect.Allow);
        await SetPermissionAsync(local.Id, "Reports.ViewProfit", PermissionEffect.Allow);
        using var localClient = ClientOf(local);
        using var visible = await localClient.GetAsync($"{Sales}/{id}", Token);
        visible.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var noExport = await localClient.GetAsync(Sales + "/export/xlsx", Token);
        noExport.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var noCost = await localClient.GetAsync("/api/v1/sale-movement", Token);
        noCost.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        var outsider = await StaffAsync(otherBranch.Id);
        foreach (string permission in new[] { "Invoices.View", "Invoices.Export", "Invoices.Print", "Warranties.View" })
        {
            await SetPermissionAsync(outsider.Id, permission, PermissionEffect.Allow);
        }

        using var outsideClient = ClientOf(outsider);
        foreach (string suffix in new[] { "", "/receipt", "/receipt/pdf", "/warranty" })
        {
            using var hidden = await outsideClient.GetAsync($"{Sales}/{id}{suffix}", Token);
            hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }

        using var otherExport = await outsideClient.GetAsync($"{Sales}/export/xlsx?branchId={setup.BranchId}", Token);
        otherExport.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        async Task<User> StaffAsync(int branchId)
        {
            var staff = await AddStaffAsync(UserType.DesktopStaff);
            var attached = await db.Users.SingleAsync(item => item.Id == staff.Id, Token);
            attached.BranchId = branchId;
            await db.SaveChangesAsync(Token);
            return attached;
        }
    }

    [Fact]
    public async Task Invoice_list_and_excel_export_split_sales_at_cairo_midnight()
    {
        // At 22:00 UTC on this winter date, Cairo changes from January 14 to January 15.
        var beforeMidnight = new DateTime(2027, 1, 14, 21, 58, 0, DateTimeKind.Utc);
        Factory.Clock.Advance(beforeMidnight - Factory.Clock.UtcNow);
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        using var before = await PostAsync(owner, AnonCash(setup, 100m), "before-cairo-midnight");
        before.StatusCode.ShouldBe(HttpStatusCode.Created);
        string first = (await BodyAsync(before)).GetProperty("number").GetString()!;

        Factory.Clock.Advance(TimeSpan.FromMinutes(4));
        using var after = await PostAsync(owner, AnonCash(setup, 100m), "after-cairo-midnight");
        after.StatusCode.ShouldBe(HttpStatusCode.Created);
        string second = (await BodyAsync(after)).GetProperty("number").GetString()!;

        using var today = await owner.GetAsync(Sales, Token);
        today.StatusCode.ShouldBe(HttpStatusCode.OK);
        var page = (await BodyAsync(today)).GetProperty("invoices");
        page.GetProperty("totalCount").GetInt32().ShouldBe(1);
        page.GetProperty("items")[0].GetProperty("number").GetString().ShouldBe(second);

        using var export = await owner.GetAsync(Sales + "/export/xlsx?from=2027-01-14&to=2027-01-14", Token);
        export.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var stream = await export.Content.ReadAsStreamAsync(Token);
        using var workbook = new XLWorkbook(stream);
        var sheet = workbook.Worksheet(1);
        sheet.LastRowUsed()!.RowNumber().ShouldBe(2);
        sheet.Cell(2, 1).GetString().ShouldBe(first);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(25)]
    [InlineData(75)]
    [InlineData(125)]
    public async Task Shipping_wallet_prepayment_and_cod_keep_the_previous_debt(int prepaid)
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var selection = await AddShippingPairAsync(client, "Wallet carrier");
        var rate = await PublishShippingRateAsync(client, selection, 25m);

        using var previous = await PostAsync(client, new PostSaleRequest
        {
            MachineKey = setup.MachineKey, CustomerId = setup.CustomerId,
            ExpectedTotal = 100m, Lines = [Line(setup, 100m)],
        }, "old-collectible-debt");
        previous.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int ownerId = await db.Users.Where(user => user.UserType == UserType.Owner).Select(user => user.Id).SingleAsync(Token);
        db.FinanceActivations.Add(new FinanceActivation
        {
            BranchId = setup.BranchId, ActivatedById = ownerId, StartedAtUtc = Factory.Clock.UtcNow, Reason = "Shipping test",
        });
        var wallet = new MoneyAccount
        {
            BranchId = setup.BranchId, Kind = AccountKind.Wallet, PaymentMethodId = setup.Wallet,
            Name = "Shipping wallet", WalletKey = "shipping-wallet",
        };
        db.MoneyAccounts.Add(wallet);
        await db.SaveChangesAsync(Token);

        decimal expectedCod = 125m - prepaid;
        var request = ShippingSale(setup, selection, rate.Id, prepaid == 0 ? [] :
            [new PostSalePaymentRequest { PaymentMethodId = setup.Wallet, Amount = prepaid, WalletAccountId = wallet.Id }]);
        using var created = await PostAsync(client, request, "shipping-sale");
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var posted = await BodyAsync(created);
        long invoiceId = posted.GetProperty("id").GetInt64();
        var shipment = posted.GetProperty("shipment");
        long shippingId = shipment.GetProperty("id").GetInt64();
        posted.GetProperty("due").GetDecimal().ShouldBe(expectedCod);
        shipment.GetProperty("codExpected").GetDecimal().ShouldBe(expectedCod);
        shipment.GetProperty("paidAtDispatch").GetDecimal().ShouldBe((decimal)prepaid);
        shipment.GetProperty("number").GetString()!.ShouldStartWith("SH-");

        using var replay = await PostAsync(client, request, "shipping-sale");
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("shipment").GetProperty("id").GetInt64().ShouldBe(shippingId);

        using var correction = new HttpRequestMessage(HttpMethod.Post, $"{Sales}/{invoiceId}/cancel")
        {
            Content = JsonContent.Create(new { machineKey = setup.MachineKey, reason = "Changed" }),
        };
        correction.Headers.Add("Idempotency-Key", "regular-cancel");
        using var blocked = await client.SendAsync(correction, Token);
        blocked.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(blocked)).ShouldBe("sale_shipping_correction_required");

        db.ChangeTracker.Clear();
        var order = await db.ShippingOrders.IgnoreQueryFilters().SingleAsync(Token);
        order.Id.ShouldBe(shippingId);
        order.SaleInvoiceId.ShouldBe(invoiceId);
        order.RateId.ShouldBe(rate.Id);
        order.Status.ShouldBe(ShippingStatus.Ready);
        var createdEvent = await db.ShippingEvents.IgnoreQueryFilters().SingleAsync(Token);
        createdEvent.ShippingOrderId.ShouldBe(shippingId);
        createdEvent.EventType.ShouldBe(ShippingEventKind.Created);

        var codEntries = await db.CustomerEntries.IgnoreQueryFilters().Where(entry => entry.Kind == CustomerEntryKind.CodAssigned)
            .ToListAsync(Token);
        var effects = await db.ShippingCustomerEffects.IgnoreQueryFilters().ToListAsync(Token);
        if (expectedCod > 0m)
        {
            var effect = effects.ShouldHaveSingleItem();
            effect.EventId.ShouldBe(createdEvent.Id);
            var codEntry = codEntries.ShouldHaveSingleItem();
            codEntry.ShippingEffectId.ShouldBe(effect.Id);
            codEntry.SignedAmount.ShouldBe(-expectedCod);
            codEntry.PaymentId.ShouldBeNull();
        }
        else
        {
            codEntries.ShouldBeEmpty();
            effects.ShouldBeEmpty();
        }

        (await db.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(100m);
        (await db.MoneyAccounts.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe((decimal)prepaid);
        (await db.CustomerPayments.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(prepaid == 0 ? 0 : 1);
        (await db.MoneyEntries.IgnoreQueryFilters().SumAsync(entry => entry.SignedAmount, Token)).ShouldBe((decimal)prepaid);
        (await db.CarrierEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.StockMovements.IgnoreQueryFilters().CountAsync(move => move.SourceId == invoiceId, Token)).ShouldBe(1);

        using var readBack = await client.GetAsync(created.Headers.Location, Token);
        readBack.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(readBack)).GetProperty("shipment").GetProperty("id").GetInt64().ShouldBe(shippingId);
    }

    [Fact]
    public async Task Failure_allocating_a_shipping_number_rolls_back_the_sale()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var selection = await AddShippingPairAsync(client, "Rollback carrier");
        var rate = await PublishShippingRateAsync(client, selection, 25m);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await db.DocumentSequences.Where(sequence => sequence.BranchId == setup.BranchId
            && sequence.DocType == DocumentType.ShippingOrder).ExecuteDeleteAsync(Token);

        using var failed = await PostAsync(client, ShippingSale(setup, selection, rate.Id, []), "shipping-rollback");
        failed.StatusCode.ShouldBe(HttpStatusCode.InternalServerError);
        (await db.SaleInvoices.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.StockMovements.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.CustomerEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.ShippingOrders.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.DocumentSequences.SingleAsync(sequence => sequence.BranchId == setup.BranchId
            && sequence.DocType == DocumentType.SaleInvoice, Token)).LastNumber.ShouldBe(0);
    }

    [Fact]
    public async Task Dispatch_is_atomic_and_tracking_is_unique_within_the_company()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync(quantity: 3);
        var selection = await AddShippingPairAsync(client, "Dispatch carrier");
        var rate = await PublishShippingRateAsync(client, selection, 25m);
        var request = ShippingSale(setup, selection, rate.Id, []);
        using var first = await PostAsync(client, request, "dispatch-first");
        using var second = await PostAsync(client, request, "dispatch-second");
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        long firstId = (await BodyAsync(first)).GetProperty("shipment").GetProperty("id").GetInt64();
        long secondId = (await BodyAsync(second)).GetProperty("shipment").GetProperty("id").GetInt64();
        string DispatchPath(long id) => $"/api/v1/shipping-orders/{id}/dispatch?branchId={setup.BranchId}";

        using var invalid = await client.PostAsJsonAsync(DispatchPath(firstId), new { trackingNo = new string('x', 101) }, Token);
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var attempts = await Task.WhenAll(
            client.PostAsJsonAsync(DispatchPath(firstId), new { trackingNo = "  Parcel-1  " }, Token),
            client.PostAsJsonAsync(DispatchPath(firstId), new { trackingNo = "Parcel-1" }, Token));
        using var dispatched = attempts[0];
        using var retry = attempts[1];
        dispatched.StatusCode.ShouldBe(HttpStatusCode.OK);
        retry.StatusCode.ShouldBe(HttpStatusCode.OK);
        var sent = await BodyAsync(dispatched);
        sent.GetProperty("trackingNo").GetString().ShouldBe("Parcel-1");
        sent.GetProperty("dispatchedAtUtc").GetDateTime().ShouldBe((await BodyAsync(retry)).GetProperty("dispatchedAtUtc").GetDateTime());

        using var changed = await client.PostAsJsonAsync(DispatchPath(firstId), new { trackingNo = "Parcel-2" }, Token);
        changed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(changed)).ShouldBe("shipping_dispatch_unavailable");

        using var duplicate = await client.PostAsJsonAsync(DispatchPath(secondId), new { trackingNo = "Parcel-1" }, Token);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(duplicate)).ShouldBe("shipping_tracking_taken");

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.ShippingOrders.IgnoreQueryFilters().SingleAsync(order => order.Id == secondId, Token)).Status.ShouldBe(ShippingStatus.Ready);

        using var noTracking = await client.PostAsJsonAsync(DispatchPath(secondId), new { trackingNo = "   " }, Token);
        noTracking.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(noTracking)).GetProperty("trackingNo").GetString().ShouldBeNull();

        using var read = await client.GetAsync(first.Headers.Location, Token);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(read)).GetProperty("shipment").GetProperty("trackingNo").GetString().ShouldBe("Parcel-1");

        var events = await db.ShippingEvents.IgnoreQueryFilters()
            .Where(row => row.EventType == ShippingEventKind.Dispatched).ToListAsync(Token);
        events.Count.ShouldBe(2);
        var dispatch = events.Single(row => row.ShippingOrderId == firstId);
        dispatch.FromStatus.ShouldBe(ShippingStatus.Ready);
        dispatch.ToStatus.ShouldBe(ShippingStatus.Dispatched);
        dispatch.ExternalReference.ShouldBe("Parcel-1");
        (await db.ShippingOrders.IgnoreQueryFilters().CountAsync(order =>
            order.Status == ShippingStatus.Dispatched && order.CodCollected == null, Token)).ShouldBe(2);
        (await db.ShippingCustomerEffects.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
        (await db.CarrierEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.CustomerPayments.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.MoneyEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.StockMovements.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(125)]
    public async Task Delivery_reviews_mismatched_cod_then_posts_the_company_balance_once(int prepaid)
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var selection = await AddShippingPairAsync(client, "Delivery carrier");
        var rate = await PublishShippingRateAsync(client, selection, 25m);
        var request = ShippingSale(setup, selection, rate.Id, prepaid == 0 ? [] :
            [new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = prepaid }]);
        using var sale = await PostAsync(client, request, "to-be-delivered");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(sale)).GetProperty("shipment").GetProperty("id").GetInt64();
        var path = $"/api/v1/shipping-orders/{id}/deliver?branchId={setup.BranchId}";
        decimal expected = 125m - prepaid;

        async Task<HttpResponseMessage> Deliver(decimal amount, string key)
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(new { codCollected = amount }),
            };
            message.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(message, Token);
        }

        using var beforeDispatch = await Deliver(expected, "before-dispatch");
        beforeDispatch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(beforeDispatch)).ShouldBe("shipping_delivery_unavailable");
        using var dispatch = await client.PostAsJsonAsync(
            $"/api/v1/shipping-orders/{id}/dispatch?branchId={setup.BranchId}", new { }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var mismatch = await Deliver(expected + 1m, "wrong-amount");
        mismatch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(mismatch)).ShouldBe("shipping_cod_review_required");
        using var mismatchRetry = await Deliver(expected + 1m, "wrong-amount");
        (await CodeAsync(mismatchRetry)).ShouldBe("shipping_cod_review_required");
        using var changedKey = await Deliver(expected, "wrong-amount");
        (await CodeAsync(changedKey)).ShouldBe("shipping_delivery_key_conflict");

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.CarrierEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.ShippingOrders.IgnoreQueryFilters().SingleAsync(Token)).Status.ShouldBe(ShippingStatus.Dispatched);

        var attempts = await Task.WhenAll(Deliver(expected, "delivery"), Deliver(expected, "delivery"));
        using var delivered = attempts[0];
        using var replay = attempts[1];
        delivered.StatusCode.ShouldBe(HttpStatusCode.OK);
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(delivered);
        body.GetProperty("codCollected").GetDecimal().ShouldBe(expected);
        body.GetProperty("deliveredAtUtc").GetDateTime()
            .ShouldBe((await BodyAsync(replay)).GetProperty("deliveredAtUtc").GetDateTime());

        db.ChangeTracker.Clear();
        (await db.ShippingOrders.IgnoreQueryFilters().SingleAsync(Token)).Status.ShouldBe(ShippingStatus.Delivered);
        var events = await db.ShippingEvents.IgnoreQueryFilters().ToListAsync(Token);
        events.Count(row => row.EventType == ShippingEventKind.DeliveryReview).ShouldBe(1);
        var deliveredEvent = events.Single(row => row.EventType == ShippingEventKind.Delivered);
        var entries = await db.CarrierEntries.IgnoreQueryFilters().OrderBy(row => row.Id).ToListAsync(Token);
        entries.Select(row => row.SignedAmount).ShouldBe(expected == 0m ? [-25m] : [expected, -25m]);
        entries.ShouldAllBe(row => row.ShippingEventId == deliveredEvent.Id);
        entries[^1].BalanceAfter.ShouldBe(expected - 25m);
        (await db.CarrierBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(expected - 25m);
        (await db.CarrierSettlements.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.MoneyEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.CustomerPayments.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(prepaid == 0 ? 0 : 1);
        (await db.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(0m);
    }

    [Fact]
    public async Task Concurrent_sale_correction_and_collection_cannot_undo_or_double_collect_shipping()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var selection = await AddShippingPairAsync(client, "Concurrent carrier");
        var rate = await PublishShippingRateAsync(client, selection, 25m);
        using var regular = await PostAsync(client, new PostSaleRequest
        {
            MachineKey = setup.MachineKey, CustomerId = setup.CustomerId,
            ExpectedTotal = 100m, Lines = [Line(setup, 100m)],
        }, "collectible-debt");
        regular.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var sale = await PostAsync(client, ShippingSale(setup, selection, rate.Id, []), "delegated-debt");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        var posted = await BodyAsync(sale);
        long invoiceId = posted.GetProperty("id").GetInt64();
        long shippingId = posted.GetProperty("shipment").GetProperty("id").GetInt64();
        var shipping = $"/api/v1/shipping-orders/{shippingId}";

        async Task<HttpResponseMessage> Send(string path, object payload, string key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        Task<HttpResponseMessage> Cancel(string key) =>
            Send($"{Sales}/{invoiceId}/cancel", new { machineKey = setup.MachineKey, reason = "Changed" }, key);
        Task<HttpResponseMessage> Collect(decimal amount, string key) =>
            Send("/api/v1/customer-payments", new
            {
                machineKey = setup.MachineKey, customerId = setup.CustomerId, paymentMethodId = setup.Cash, amount,
            }, key);

        var handoff = await Task.WhenAll(
            Send($"{shipping}/dispatch", new { trackingNo = "PARCEL" }, "dispatch"),
            Cancel("cancel-during-dispatch"));
        using var dispatch = handoff[0];
        using var dispatchCancellation = handoff[1];
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);
        dispatchCancellation.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(dispatchCancellation)).ShouldBe("sale_shipping_correction_required");

        using var overpayment = await Collect(101m, "include-delegated-cod");
        overpayment.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(overpayment)).ShouldBe("customer_payment_exceeds_debt");

        var attempts = await Task.WhenAll(
            Send($"{shipping}/deliver", new { codCollected = 125m }, "first-delivery"),
            Send($"{shipping}/deliver", new { codCollected = 125m }, "second-delivery"),
            Cancel("cancel-during-delivery"),
            Collect(100m, "collect-regular-debt"));
        using var firstDelivery = attempts[0];
        using var secondDelivery = attempts[1];
        using var deliveryCancellation = attempts[2];
        using var regularPayment = attempts[3];
        firstDelivery.StatusCode.ShouldBe(HttpStatusCode.OK);
        secondDelivery.StatusCode.ShouldBe(HttpStatusCode.OK);
        deliveryCancellation.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(deliveryCancellation)).ShouldBe("sale_shipping_correction_required");
        regularPayment.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.SaleInvoices.IgnoreQueryFilters().SingleAsync(row => row.Id == invoiceId, Token))
            .Status.ShouldBe(SaleInvoiceStatus.Posted);
        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(Token)).Quantity.ShouldBe(0);
        (await db.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(0m);
        var payment = await db.CustomerPayments.IgnoreQueryFilters().SingleAsync(Token);
        payment.Amount.ShouldBe(100m);
        payment.InvoiceId.ShouldBeNull();
        (await db.ShippingEvents.IgnoreQueryFilters().CountAsync(row => row.EventType == ShippingEventKind.Delivered, Token))
            .ShouldBe(1);
        (await db.CarrierEntries.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
        (await db.CarrierBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(100m);
    }

    [Fact]
    public async Task Shipping_access_enforces_branch_and_collection_permission()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var pair = await AddShippingPairAsync(owner, "Branch isolation carrier");
        var rate = await PublishShippingRateAsync(owner, pair, 25m);
        using var sale = await PostAsync(owner, ShippingSale(setup, pair, rate.Id, []), "shipping-access");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(sale)).GetProperty("shipment").GetProperty("id").GetInt64();
        string path = $"/api/v1/shipping-orders/{id}";

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var other = new Branch { Name = "Other shipping branch" };
        db.Branches.Add(other);
        await db.SaveChangesAsync(Token);

        var local = await BranchStaffAsync(setup.BranchId);
        var outsider = await BranchStaffAsync(other.Id);
        foreach (var staff in new[] { local, outsider })
        {
            await SetPermissionAsync(staff.Id, "ShippingOrders.View", PermissionEffect.Allow);
            await SetPermissionAsync(staff.Id, "ShippingOrders.Update", PermissionEffect.Allow);
        }
        await SetPermissionAsync(outsider.Id, "ShippingOrders.ConfirmCollection", PermissionEffect.Allow);

        using var localClient = ClientOf(local);
        using var outsideClient = ClientOf(outsider);
        using var visible = await localClient.GetAsync(path, Token);
        visible.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var hidden = await outsideClient.GetAsync(path, Token);
        hidden.StatusCode.ShouldBe(HttpStatusCode.NotFound);
        using var forbidden = await outsideClient.PostAsJsonAsync($"{path}/dispatch?branchId={setup.BranchId}", new { }, Token);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var missingDispatch = await outsideClient.PostAsJsonAsync($"{path}/dispatch", new { }, Token);
        missingDispatch.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        using var dispatch = await localClient.PostAsJsonAsync($"{path}/dispatch", new { }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var deniedCollection = await localClient.PostAsJsonAsync($"{path}/deliver", new { codCollected = 125m }, Token);
        deniedCollection.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var missingCollection = await outsideClient.PostAsJsonAsync($"{path}/deliver", new { codCollected = 125m }, Token);
        missingCollection.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        (await db.ShippingOrders.IgnoreQueryFilters().SingleAsync(row => row.Id == id, Token)).Status.ShouldBe(ShippingStatus.Dispatched);
        (await db.ShippingEvents.IgnoreQueryFilters().CountAsync(row => row.ShippingOrderId == id &&
            row.EventType == ShippingEventKind.Dispatched, Token)).ShouldBe(1);
        (await db.CarrierEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();

        using var collected = await owner.PostAsJsonAsync($"{path}/deliver", new { codCollected = 125m }, Token);
        collected.StatusCode.ShouldBe(HttpStatusCode.OK);
        var entries = await db.CarrierEntries.IgnoreQueryFilters().Where(row => row.ShippingOrderId == id).ToListAsync(Token);
        entries.Count.ShouldBe(2);
        entries.ShouldAllBe(row => row.BranchId == setup.BranchId);

        async Task<User> BranchStaffAsync(int branchId)
        {
            var user = await AddStaffAsync(UserType.DesktopStaff);
            var staff = await db.Users.SingleAsync(row => row.Id == user.Id, Token);
            staff.BranchId = branchId;
            await db.SaveChangesAsync(Token);
            return staff;
        }
    }

    [Fact]
    public async Task Concurrent_delivery_and_refusal_post_only_the_winning_carrier_movement()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var pair = await AddShippingPairAsync(client, "Delivery or refusal carrier");
        var rate = await PublishShippingRateAsync(client, pair, 25m);
        using var sale = await PostAsync(client, ShippingSale(setup, pair, rate.Id, []), "delivery-refusal-sale");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(sale)).GetProperty("shipment").GetProperty("id").GetInt64();
        string path = $"/api/v1/shipping-orders/{id}";
        using var dispatch = await client.PostAsJsonAsync($"{path}/dispatch", new { }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);

        Task<HttpResponseMessage> DeliverAsync() =>
            SendAsync("deliver", new { codCollected = 125m }, "delivery");
        Task<HttpResponseMessage> RefuseAsync() =>
            SendAsync("refuse", new { reason = "Recipient refused", outboundActual = 20m, returnActual = 8m }, "refusal");

        var outcomes = await Task.WhenAll(DeliverAsync(), RefuseAsync());
        using var delivered = outcomes[0];
        using var refused = outcomes[1];
        outcomes.Count(response => response.StatusCode == HttpStatusCode.OK).ShouldBe(1);
        outcomes.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);
        bool deliveryWon = delivered.StatusCode == HttpStatusCode.OK;
        (await CodeAsync(deliveryWon ? refused : delivered))
            .ShouldBe(deliveryWon ? "shipping_refusal_unavailable" : "shipping_delivery_unavailable");
        using var replay = await (deliveryWon ? DeliverAsync() : RefuseAsync());
        replay.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var shipment = await db.ShippingOrders.IgnoreQueryFilters().SingleAsync(row => row.Id == id, Token);
        shipment.Status.ShouldBe(deliveryWon ? ShippingStatus.Delivered : ShippingStatus.ReturnInTransit);
        var events = await db.ShippingEvents.IgnoreQueryFilters().Where(row => row.ShippingOrderId == id).ToListAsync(Token);
        events.Count(row => row.EventType == ShippingEventKind.Delivered).ShouldBe(deliveryWon ? 1 : 0);
        events.Count(row => row.EventType == ShippingEventKind.Refused).ShouldBe(deliveryWon ? 0 : 1);
        (await db.ShipmentReturns.IgnoreQueryFilters().CountAsync(row => row.ShippingOrderId == id, Token)).ShouldBe(deliveryWon ? 0 : 1);
        var entries = await db.CarrierEntries.IgnoreQueryFilters().Where(row => row.ShippingOrderId == id)
            .OrderBy(row => row.Id).Select(row => row.SignedAmount).ToListAsync(Token);
        entries.ShouldBe(deliveryWon ? new[] { 125m, -25m } : new[] { -20m, -8m });
        (await db.CarrierBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(deliveryWon ? 100m : -28m);

        async Task<HttpResponseMessage> SendAsync(string action, object payload, string key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{path}/{action}") { Content = JsonContent.Create(payload) };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }
    }

    [Fact]
    public async Task Carrier_statement_and_shipping_reports_share_balances_and_export_filters()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var pair = await AddShippingPairAsync(client, "Statement carrier");
        var rate = await PublishShippingRateAsync(client, pair, 25m);
        var request = ShippingSale(setup, pair, rate.Id, []);
        using var first = await PostAsync(client, request, "statement-delivered");
        using var second = await PostAsync(client, request, "statement-pending");
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        var posted = await BodyAsync(first);
        long shipmentId = posted.GetProperty("shipment").GetProperty("id").GetInt64();
        long invoiceId = posted.GetProperty("id").GetInt64();
        string? invoiceNumber = posted.GetProperty("number").GetString();

        string shipping = $"/api/v1/shipping-orders/{shipmentId}";
        using var dispatch = await client.PostAsJsonAsync($"{shipping}/dispatch", new { trackingNo = "ST-1" }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var delivered = await client.PostAsJsonAsync($"{shipping}/deliver", new { codCollected = 125m }, Token);
        delivered.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var other = new Branch { Name = "Other statement branch" };
        db.Branches.Add(other);
        var carrier = await db.ShippingCompanies.SingleAsync(row => row.Id == pair.CompanyId, Token);
        carrier.IsActive = false;
        await db.SaveChangesAsync(Token);
        string path = $"/api/v1/shipping-companies/{pair.CompanyId}/statement";
        async Task<CarrierStatement> Statement(string query)
        {
            using var response = await client.GetAsync(path + query, Token);
            response.StatusCode.ShouldBe(HttpStatusCode.OK);
            return (await response.Content.ReadFromJsonAsync<CarrierStatement>(new System.Text.Json.JsonSerializerOptions(
                System.Text.Json.JsonSerializerDefaults.Web)
            {
                Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
            }, Token)).ShouldNotBeNull();
        }

        var current = await Statement($"?branchId={setup.BranchId}&pageSize=1");
        current.IsActive.ShouldBeFalse();
        current.Totals.OpeningBalance.ShouldBe(0m);
        current.Totals.CurrentBalance.ShouldBe(100m);
        current.Totals.ClosingBalance.ShouldBe(100m);
        current.Totals.CodCollected.ShouldBe(125m);
        current.Totals.OutboundFees.ShouldBe(25m);
        current.Totals.CashReceived.ShouldBe(0m);
        current.Entries.TotalCount.ShouldBe(2);
        current.Entries.Items.ShouldHaveSingleItem().Kind.ShouldBe(CarrierEntryKind.CodCollected);
        current.Shipments.TotalCount.ShouldBe(2);
        var invoice = current.Shipments.Items[0];
        invoice.ShippingOrderId.ShouldBe(shipmentId);
        invoice.SaleInvoiceId.ShouldBe(invoiceId);
        invoice.SaleInvoiceNumber.ShouldBe(invoiceNumber);
        invoice.OpenBalance.ShouldBe(100m);
        var pending = current.Shipments.Items[1];
        pending.CodExpected.ShouldBe(125m);
        pending.CodCollected.ShouldBeNull();
        pending.OpenBalance.ShouldBe(0m);

        var next = await Statement($"?branchId={setup.BranchId}&page=2&pageSize=1&onlyOutstanding=true");
        next.Entries.Items.ShouldHaveSingleItem().SignedAmount.ShouldBe(-25m);
        next.Shipments.Items.ShouldHaveSingleItem().ShippingOrderId.ShouldBe(shipmentId);

        var futureDate = Factory.Clock.UtcNow.AddDays(2).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var future = await Statement($"?branchId={setup.BranchId}&fromDate={futureDate}&toDate={futureDate}");
        future.Totals.OpeningBalance.ShouldBe(100m);
        future.Totals.ClosingBalance.ShouldBe(100m);
        future.Totals.CodCollected.ShouldBe(0m);
        future.Entries.TotalCount.ShouldBe(0);
        future.Shipments.TotalCount.ShouldBe(2);

        var empty = await Statement($"?branchId={other.Id}");
        empty.Totals.CurrentBalance.ShouldBe(0m);
        empty.Entries.TotalCount.ShouldBe(0);
        empty.Shipments.TotalCount.ShouldBe(0);

        var filters = $"?branchId={setup.BranchId}&companyId={pair.CompanyId}&pageSize=1";
        var outstanding = filters + "&settlement=Outstanding&search=00201012345678";
        using var orders = await client.GetAsync("/api/v1/shipping-orders" + outstanding, Token);
        orders.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(orders)).GetProperty("items")[0].GetProperty("id").GetInt64().ShouldBe(shipmentId);
        using var detail = await client.GetAsync($"/api/v1/shipping-orders/{shipmentId}?branchId={setup.BranchId}", Token);
        detail.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(detail)).GetProperty("recipientPhone").GetString().ShouldBe("01012345678");
        using var isolated = await client.GetAsync($"/api/v1/shipping-orders/{shipmentId}?branchId={other.Id}", Token);
        isolated.StatusCode.ShouldBe(HttpStatusCode.NotFound);

        const string reportPath = "/api/v1/reports/shipping";
        using var report = await client.GetAsync(reportPath + filters, Token);
        report.StatusCode.ShouldBe(HttpStatusCode.OK);
        var reportBody = await BodyAsync(report);
        reportBody.GetProperty("shipments").GetProperty("totalCount").GetInt32().ShouldBe(2);
        reportBody.GetProperty("shipments").GetProperty("items").GetArrayLength().ShouldBe(1);
        var summary = reportBody.GetProperty("companies")[0];
        summary.GetProperty("deliveredOutstanding").GetInt32().ShouldBe(1);
        summary.GetProperty("codCollected").GetDecimal().ShouldBe(125m);
        summary.GetProperty("carrierFees").GetDecimal().ShouldBe(25m);
        summary.GetProperty("openBalance").GetDecimal().ShouldBe(current.Totals.CurrentBalance);
        using var scopedReport = await client.GetAsync(reportPath + outstanding, Token);
        scopedReport.StatusCode.ShouldBe(HttpStatusCode.OK);
        var scoped = await BodyAsync(scopedReport);
        scoped.GetProperty("shipments").GetProperty("items")[0].GetProperty("id").GetInt64().ShouldBe(shipmentId);
        var filtered = scoped.GetProperty("companies")[0];
        filtered.GetProperty("shipments").GetInt32().ShouldBe(1);
        filtered.GetProperty("openBalance").GetDecimal().ShouldBe(100m);

        using var reportExcel = await client.GetAsync(reportPath + "/export/xlsx" + filters, Token);
        reportExcel.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var reportStream = new MemoryStream(await reportExcel.Content.ReadAsByteArrayAsync(Token));
        using var workbook = new XLWorkbook(reportStream);
        workbook.Worksheet(4).LastRowUsed()!.RowNumber().ShouldBe(3);
        workbook.Worksheet(3).Cell(2, 8).GetValue<decimal>().ShouldBe(100m);
        workbook.Worksheets.SelectMany(sheet => sheet.CellsUsed()).Any(cell => cell.GetString() == "01012345678").ShouldBeFalse();

        using var statementExcel = await client.GetAsync(path + $"/export/xlsx?branchId={setup.BranchId}&pageSize=1&onlyOutstanding=true", Token);
        statementExcel.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var statementStream = new MemoryStream(await statementExcel.Content.ReadAsByteArrayAsync(Token));
        using var statementBook = new XLWorkbook(statementStream);
        statementBook.Worksheet(2).LastRowUsed()!.RowNumber().ShouldBe(3);
        statementBook.Worksheet(2).Cell(3, 5).GetValue<decimal>().ShouldBe(100m);
        statementBook.Worksheet(3).LastRowUsed()!.RowNumber().ShouldBe(2);
        using var reportPdf = await client.GetAsync(reportPath + "/export/pdf" + outstanding, Token);
        reportPdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        reportPdf.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        (await reportPdf.Content.ReadAsByteArrayAsync(Token)).AsSpan().StartsWith("%PDF"u8).ShouldBeTrue();
        using var print = await client.GetAsync(path + $"/print?branchId={setup.BranchId}&onlyOutstanding=true", Token);
        print.StatusCode.ShouldBe(HttpStatusCode.OK);
        print.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("inline");
        (await print.Content.ReadAsByteArrayAsync(Token)).AsSpan().StartsWith("%PDF"u8).ShouldBeTrue();
    }

    [Fact]
    public async Task Carrier_settlements_post_and_reverse_offsets_partial_remittances_and_payouts_once()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync(quantity: 4);
        var pair = await AddShippingPairAsync(client, "Settlement carrier");
        var rate = await PublishShippingRateAsync(client, pair, 25m);
        async Task<long> Deliver(string key, int prepaid)
        {
            var request = ShippingSale(setup, pair, rate.Id, prepaid == 0 ? [] :
                [new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = prepaid }]);
            using var sale = await PostAsync(client, request, key);
            sale.StatusCode.ShouldBe(HttpStatusCode.Created);
            long id = (await BodyAsync(sale)).GetProperty("shipment").GetProperty("id").GetInt64();
            using var dispatch = await client.PostAsJsonAsync($"/api/v1/shipping-orders/{id}/dispatch", new { }, Token);
            dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);
            using var delivery = await client.PostAsJsonAsync($"/api/v1/shipping-orders/{id}/deliver",
                new { codCollected = 125m - prepaid }, Token);
            delivery.StatusCode.ShouldBe(HttpStatusCode.OK);
            return id;
        }

        long first = await Deliver("settlement-first", 0);
        long second = await Deliver("settlement-second", 0);
        long offsetFee = await Deliver("settlement-offset-fee", 125);
        long payableFee = await Deliver("settlement-payable-fee", 125);
        const string path = "/api/v1/shipping-settlements";

        async Task<HttpResponseMessage> Settle(string key, Guid documentKey, long? accountId, params CarrierSettlementLine[] lines)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path)
            {
                Content = JsonContent.Create(new PostCarrierSettlementRequest
                {
                    BranchId = setup.BranchId, CompanyId = pair.CompanyId, ClientSettlementKey = documentKey,
                    AccountId = accountId, Lines = lines,
                }),
            };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        var offsetLines = new CarrierSettlementLine[] { new(first, 25m), new(offsetFee, -25m) };
        using var offset = await Settle("offset", Guid.NewGuid(), null, offsetLines);
        offset.StatusCode.ShouldBe(HttpStatusCode.Created);
        var offsetBody = await BodyAsync(offset);
        offsetBody.GetProperty("netAmount").GetDecimal().ShouldBe(0m);
        offsetBody.GetProperty("moneyTransactionId").GetRawText().ShouldBe("null");

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.MoneyTransactions.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        int ownerId = await db.Users.Where(row => row.UserType == UserType.Owner).Select(row => row.Id).SingleAsync(Token);
        db.FinanceActivations.Add(new FinanceActivation
        {
            BranchId = setup.BranchId, ActivatedById = ownerId, StartedAtUtc = Factory.Clock.UtcNow, Reason = "Carrier settlement test",
        });
        var wallet = new MoneyAccount
        {
            BranchId = setup.BranchId, Kind = AccountKind.Wallet, PaymentMethodId = setup.Wallet,
            Name = "Settlement wallet", WalletKey = "settlement-wallet",
        };
        db.MoneyAccounts.Add(wallet);
        await db.SaveChangesAsync(Token);

        using var unfunded = await Settle("unfunded", Guid.NewGuid(), wallet.Id, new CarrierSettlementLine(payableFee, -25m));
        unfunded.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var partial = new CarrierSettlementLine[] { new(first, 40m), new(second, 50m) };
        using var preview = await client.PostAsJsonAsync(path + "/preview", new CarrierSettlementPreviewRequest
        {
            BranchId = setup.BranchId, CompanyId = pair.CompanyId, Lines = partial,
        }, Token);
        preview.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(preview)).GetProperty("netAmount").GetDecimal().ShouldBe(90m);

        var documentKey = Guid.NewGuid();
        using var receipt = await Settle("partial", documentKey, wallet.Id, partial);
        receipt.StatusCode.ShouldBe(HttpStatusCode.Created);
        var receiptBody = await BodyAsync(receipt);
        using var replay = await Settle("partial-retry", documentKey, wallet.Id, partial.Reverse().ToArray());
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(receiptBody.GetProperty("id").GetInt64());

        var race = await Task.WhenAll(
            Settle("remaining-a", Guid.NewGuid(), wallet.Id, new CarrierSettlementLine(first, 35m)),
            Settle("remaining-b", Guid.NewGuid(), wallet.Id, new CarrierSettlementLine(first, 35m)));
        using var left = race[0];
        using var right = race[1];
        race.Count(response => response.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        race.Count(response => response.StatusCode == HttpStatusCode.Conflict).ShouldBe(1);

        using var payout = await Settle("payout", Guid.NewGuid(), wallet.Id, new CarrierSettlementLine(payableFee, -25m));
        payout.StatusCode.ShouldBe(HttpStatusCode.Created);
        long payoutId = (await BodyAsync(payout)).GetProperty("id").GetInt64();

        using var movements = await client.GetAsync(
            $"/api/v1/reports/finance/movements?kind=CarrierSettlement&accountId={wallet.Id}", Token);
        movements.StatusCode.ShouldBe(HttpStatusCode.OK);
        var movementReport = await BodyAsync(movements);
        movementReport.GetProperty("carrierSettlementNet").GetDecimal().ShouldBe(100m);
        var movementRows = movementReport.GetProperty("entries").GetProperty("items");
        movementRows.GetArrayLength().ShouldBe(3);
        movementRows[0].GetProperty("carrierSettlementId").GetInt64()
            .ShouldBe(payoutId);
        movementRows[0].GetProperty("carrierSettlementNumber").GetString()!.ShouldStartWith("CS-");
        using var balances = await client.GetAsync("/api/v1/reports/finance/balances", Token);
        balances.StatusCode.ShouldBe(HttpStatusCode.OK);
        var position = await BodyAsync(balances);
        position.GetProperty("carrierReceivables").GetDecimal().ShouldBe(50m);
        position.GetProperty("carrierPayables").GetDecimal().ShouldBe(0m);
        position.GetProperty("customerReceivables").GetDecimal().ShouldBe(0m);
        position.GetProperty("delegatedCodOutstanding").GetDecimal().ShouldBe(0m);

        db.ChangeTracker.Clear();
        (await db.MoneyAccounts.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(100m);
        var money = await db.MoneyEntries.IgnoreQueryFilters().OrderBy(row => row.Id).Select(row => row.SignedAmount).ToListAsync(Token);
        money.ShouldBe(new[] { 90m, 35m, -25m });
        (await db.CarrierSettlements.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(4);
        (await db.CarrierAllocations.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(6);
        (await db.CarrierBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(50m);
        (await ShippingReconciliationTests.ReadIssuesAsync(db, Token)).ShouldBeEmpty();
        (await db.CustomerPayments.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);

        async Task<HttpResponseMessage> Reverse(long id, string key, Guid documentKey)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{path}/{id}/reverse")
            {
                Content = JsonContent.Create(new ReverseCarrierSettlementRequest
                {
                    BranchId = setup.BranchId, ClientSettlementKey = documentKey, Reason = "Carrier statement correction",
                }),
            };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        long receiptId = receiptBody.GetProperty("id").GetInt64();
        long raceId = (await BodyAsync(left.StatusCode == HttpStatusCode.Created ? left : right)).GetProperty("id").GetInt64();
        using var conflicting = await Reverse(receiptId, "reverse-too-early", Guid.NewGuid());
        conflicting.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(conflicting)).ShouldBe("carrier_settlement_reversal_unavailable");

        var reversalKey = Guid.NewGuid();
        var reversalRace = await Task.WhenAll(Reverse(raceId, "reverse-a", reversalKey), Reverse(raceId, "reverse-b", reversalKey));
        using var reversalA = reversalRace[0];
        using var reversalB = reversalRace[1];
        reversalA.StatusCode.ShouldBe(HttpStatusCode.Created);
        reversalB.StatusCode.ShouldBe(HttpStatusCode.Created);
        var reversed = await BodyAsync(reversalA);
        long reversalId = reversed.GetProperty("id").GetInt64();
        (await BodyAsync(reversalB)).GetProperty("id").GetInt64().ShouldBe(reversalId);
        reversed.GetProperty("reversalOfId").GetInt64().ShouldBe(raceId);
        reversed.GetProperty("netAmount").GetDecimal().ShouldBe(-35m);

        using var repeated = await Reverse(raceId, "already-reversed", Guid.NewGuid());
        repeated.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var reversalOfReversal = await Reverse(reversalId, "reverse-reversal", Guid.NewGuid());
        reversalOfReversal.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var reversePayout = await Reverse(payoutId, "reverse-payout", Guid.NewGuid());
        reversePayout.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var reverseReceipt = await Reverse(receiptId, "reverse-receipt", Guid.NewGuid());
        reverseReceipt.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var reverseOffset = await Reverse(offsetBody.GetProperty("id").GetInt64(), "reverse-offset", Guid.NewGuid());
        reverseOffset.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(reverseOffset)).GetProperty("moneyTransactionId").GetRawText().ShouldBe("null");

        db.ChangeTracker.Clear();
        (await db.MoneyAccounts.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(0m);
        (await db.CarrierBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(150m);
        (await db.CarrierSettlements.IgnoreQueryFilters().CountAsync(row => row.ReversalOfId != null, Token)).ShouldBe(4);
        (await db.CarrierAllocations.IgnoreQueryFilters().CountAsync(row => row.OriginalAllocationId != null, Token)).ShouldBe(6);
        (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(row => row.ReversalOfId != null, Token)).ShouldBe(3);
        (await db.CarrierEntries.IgnoreQueryFilters().CountAsync(row =>
            row.Kind == CarrierEntryKind.SettlementReversal && row.ReversalOfId != null, Token)).ShouldBe(6);
        var reversedMoney = await db.MoneyEntries.IgnoreQueryFilters().Where(row => row.Role == EntryRole.Reversal)
            .OrderBy(row => row.Id).Select(row => row.SignedAmount).ToListAsync(Token);
        reversedMoney.ShouldBe(new[] { -35m, 25m, -90m });
        using var reversedReport = await client.GetAsync(
            $"/api/v1/reports/finance/movements?kind=CarrierSettlement&accountId={wallet.Id}", Token);
        reversedReport.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(reversedReport)).GetProperty("carrierSettlementNet").GetDecimal().ShouldBe(0m);
        (await ShippingReconciliationTests.ReadIssuesAsync(db, Token)).ShouldBeEmpty();
        (await db.CustomerPayments.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
    }

    [Fact]
    public async Task Carrier_drawer_reversal_uses_the_current_shift_and_preserves_the_closed_snapshot()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var pair = await AddShippingPairAsync(client, "Drawer carrier");
        var rate = await PublishShippingRateAsync(client, pair, 25m);
        using var sale = await PostAsync(client, ShippingSale(setup, pair, rate.Id, []), "drawer-shipment");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        long shipmentId = (await BodyAsync(sale)).GetProperty("shipment").GetProperty("id").GetInt64();
        string orderPath = $"/api/v1/shipping-orders/{shipmentId}";
        using var dispatch = await client.PostAsJsonAsync(orderPath + "/dispatch", new { }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var delivered = await client.PostAsJsonAsync(orderPath + "/deliver", new { codCollected = 125m }, Token);
        delivered.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var originalShift = await db.Shifts.IgnoreQueryFilters().SingleAsync(row => row.Id == setup.ShiftId, Token);
        var at = Factory.Clock.UtcNow;
        db.FinanceActivations.Add(new FinanceActivation
        {
            BranchId = setup.BranchId, ActivatedById = originalShift.CashierId, StartedAtUtc = at, Reason = "Drawer test",
        });
        var drawer = new MoneyAccount
        {
            BranchId = setup.BranchId, Kind = AccountKind.Drawer, TerminalId = originalShift.TerminalId, Name = "Carrier drawer",
        };
        db.MoneyAccounts.Add(drawer);
        await db.SaveChangesAsync(Token);

        async Task<HttpResponseMessage> Send(string path, object payload, string key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(payload) };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        const string path = "/api/v1/shipping-settlements";
        using var receipt = await Send(path, new PostCarrierSettlementRequest
        {
            BranchId = setup.BranchId, CompanyId = pair.CompanyId, ClientSettlementKey = Guid.NewGuid(),
            AccountId = drawer.Id, ShiftId = originalShift.Id, Lines = [new(shipmentId, 100m)],
        }, "drawer-receipt");
        receipt.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(receipt)).GetProperty("id").GetInt64();

        originalShift.Close(originalShift.CashierId, at, 100m, 100m);
        await db.SaveChangesAsync(Token);
        var nextShift = Shift.Open(setup.BranchId, originalShift.TerminalId, originalShift.CashierId, at.AddSeconds(1), 100m);
        db.Shifts.Add(nextShift);
        await db.SaveChangesAsync(Token);
        var key = Guid.NewGuid();

        using var blocked = await Send($"{path}/{id}/reverse", new ReverseCarrierSettlementRequest
        {
            BranchId = setup.BranchId, ClientSettlementKey = key, ShiftId = originalShift.Id, Reason = "Drawer correction",
        }, "closed-shift-reversal");
        blocked.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var reversal = await Send($"{path}/{id}/reverse", new ReverseCarrierSettlementRequest
        {
            BranchId = setup.BranchId, ClientSettlementKey = key, ShiftId = nextShift.Id, Reason = "Drawer correction",
        }, "current-shift-reversal");
        reversal.StatusCode.ShouldBe(HttpStatusCode.Created);

        db.ChangeTracker.Clear();
        var rows = await db.MoneyEntries.IgnoreQueryFilters().OrderBy(row => row.Id).ToArrayAsync(Token);
        rows.Length.ShouldBe(2);
        rows[0].ShiftId.ShouldBe(originalShift.Id);
        rows[1].ShiftId.ShouldBe(nextShift.Id);
        rows[1].AccountId.ShouldBe(drawer.Id);
        rows[1].SignedAmount.ShouldBe(-100m);
        var closed = await db.Shifts.IgnoreQueryFilters().SingleAsync(row => row.Id == originalShift.Id, Token);
        closed.ExpectedCash.ShouldBe(100m);
        closed.ActualCash.ShouldBe(100m);
        closed.ClosedAtUtc.ShouldBe(at);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Refusal_recognizes_only_confirmed_carrier_costs_and_leaves_stock_unchanged(bool costsKnown)
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var pair = await AddShippingPairAsync(client, "Refusal carrier");
        var rate = await PublishShippingRateAsync(client, pair, 25m);
        using var sale = await PostAsync(client, ShippingSale(setup, pair, rate.Id, []), "refused-sale");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(sale)).GetProperty("shipment").GetProperty("id").GetInt64();
        string path = $"/api/v1/shipping-orders/{id}";
        using var dispatch = await client.PostAsJsonAsync(path + "/dispatch", new { }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);

        async Task<HttpResponseMessage> Send(string action, object body, string key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path + "/" + action) { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        decimal returnFee = costsKnown ? 8m : 0m;
        var refusal = new RefuseShippingOrderRequest
        {
            Reason = "Recipient refused delivery", OutboundActual = 20m, ReturnActual = costsKnown ? returnFee : null,
        };
        using var rejected = await Send("refuse", refusal, "report-refusal");
        rejected.StatusCode.ShouldBe(HttpStatusCode.OK);
        var result = await BodyAsync(rejected);
        result.GetProperty("shipment").GetProperty("status").GetString().ShouldBe("ReturnInTransit");
        result.GetProperty("shipment").GetProperty("codCollected").GetRawText().ShouldBe("null");
        using var replay = await Send("refuse", refusal, "report-refusal");
        (await BodyAsync(replay)).GetProperty("returnId").GetInt64().ShouldBe(result.GetProperty("returnId").GetInt64());

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        if (!costsKnown)
        {
            result.GetProperty("costsConfirmedAtUtc").GetRawText().ShouldBe("null");
            (await db.CarrierEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
            (await db.CarrierBranchBalances.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
            using var missing = await Send("confirm-refusal-costs", new { outboundActual = 20m }, "missing-return-cost");
            missing.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        }

        var costs = new ShippingRefusalCostsRequest { OutboundActual = 20m, ReturnActual = returnFee };
        var attempts = await Task.WhenAll(
            Send("confirm-refusal-costs", costs, "confirm-costs-a"),
            Send("confirm-refusal-costs", costs, "confirm-costs-b"));
        using var first = attempts[0];
        using var second = attempts[1];
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(first)).GetProperty("returnActual").GetDecimal().ShouldBe(returnFee);
        using var changed = await Send("confirm-refusal-costs", new { outboundActual = 21m, returnActual = returnFee }, "edited-costs");
        changed.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var delivery = await client.PostAsJsonAsync(path + "/deliver", new { codCollected = 125m }, Token);
        delivery.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var shipment = await db.ShipmentReturns.IgnoreQueryFilters().SingleAsync(Token);
        shipment.CostsConfirmedAtUtc.ShouldNotBeNull();
        shipment.LossBearer.ShouldBeNull();
        shipment.ReceivedAtUtc.ShouldBeNull();
        shipment.SaleReturnId.ShouldBeNull();
        var events = await db.ShippingEvents.IgnoreQueryFilters().ToListAsync(Token);
        var costsEvent = events.Single(row => row.EventType == ShippingEventKind.RefusalCostsConfirmed);
        events.Single(row => row.EventType == ShippingEventKind.Refused).Id.ShouldBe(shipment.RefusalEventId);
        var entries = await db.CarrierEntries.IgnoreQueryFilters().OrderBy(row => row.Id).ToListAsync(Token);
        entries.Select(row => row.SignedAmount).ShouldBe(costsKnown ? [-20m, -8m] : [-20m]);
        entries.ShouldAllBe(row => row.ShippingEventId == costsEvent.Id);
        (await db.CarrierBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(-20m - returnFee);
        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(Token)).Quantity.ShouldBe(1);
        (await db.StockMovements.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await db.ShippingCustomerEffects.IgnoreQueryFilters().SingleAsync(Token)).Kind.ShouldBe(ShippingCustomerEffectKind.CodAssigned);
        (await db.CustomerPayments.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.MoneyEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Returned_shipment_inspection_and_posting_match_quantities_and_serials(bool serialized)
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync(serialTracked: serialized);
        var pair = await AddShippingPairAsync(client, "Inspection carrier");
        var rate = await PublishShippingRateAsync(client, pair, 25m);
        int shipped = serialized ? 1 : 2;
        var shipping = ShippingSale(setup, pair, rate.Id, []);
        var request = new PostSaleRequest
        {
            MachineKey = setup.MachineKey, CustomerId = setup.CustomerId, ExpectedTotal = shipped * 100m + 25m,
            Delivery = shipping.Delivery,
            Payments = [new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = 75m }],
            Lines = [new PostSaleLineRequest
            {
                VariantId = setup.VariantId, Quantity = shipped, ExpectedCatalogUnitPrice = 100m,
                ProductUnitIds = setup.UnitId is long unitId ? [unitId] : [],
            }],
        };
        using var sale = await PostAsync(client, request, "inspection-sale");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(sale)).GetProperty("shipment").GetProperty("id").GetInt64();
        string path = $"/api/v1/shipping-orders/{id}";
        using var dispatch = await client.PostAsJsonAsync(path + "/dispatch", new { }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);

        async Task<HttpResponseMessage> Send(string action, object payload, string key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path + "/" + action) { Content = JsonContent.Create(payload) };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        using var refused = await Send("refuse", new { reason = "Rejected", outboundActual = 20m, returnActual = 0m }, "inspect-refused");
        refused.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var beforeReceipt = await Send("inspect-return", new InspectShippingReturnRequest { Lines = [] }, "before-return-receipt");
        beforeReceipt.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var receipts = await Task.WhenAll(Send("receive-return", new { }, "receive-return-a"),
            Send("receive-return", new { }, "receive-return-b"));
        using var receiptA = receipts[0];
        using var receiptB = receipts[1];
        receiptA.StatusCode.ShouldBe(HttpStatusCode.OK);
        receiptB.StatusCode.ShouldBe(HttpStatusCode.OK);
        var received = await BodyAsync(receiptA);
        received.GetProperty("shipment").GetProperty("status").GetString().ShouldBe("Inspecting");
        received.GetProperty("receivedAtUtc").GetDateTime()
            .ShouldBe((await BodyAsync(receiptB)).GetProperty("receivedAtUtc").GetDateTime());

        ShippingReturnInspectionLineRequest Line(SaleReturnDisposition disposition, int quantity, string? serial = null) =>
            new()
            {
                SourceLineNo = 1, Disposition = disposition, Quantity = quantity,
                Units = serial is not null ? [new InspectedShippingUnit { Serial1 = serial }] : [],
            };

        using var partial = await Send("inspect-return", new InspectShippingReturnRequest
        {
            Lines = serialized ? [] : [Line(SaleReturnDisposition.Sellable, 1)],
        }, "partial-count");
        partial.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(partial)).GetProperty("inspectedAtUtc").GetRawText().ShouldBe("null");

        using var wrong = await Send("inspect-return", new InspectShippingReturnRequest
        {
            Lines = serialized ? [Line(SaleReturnDisposition.Damaged, 1, "WRONG")] : [Line(SaleReturnDisposition.Sellable, 3)],
        }, "wrong-parcel");
        wrong.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(wrong)).ShouldBe("shipping_return_inspection_mismatch");

        using var inspection = await Send("inspect-return", new InspectShippingReturnRequest
        {
            Lines = serialized ? [Line(SaleReturnDisposition.Damaged, 1, "SALE-SERIAL-1")] :
                [Line(SaleReturnDisposition.Sellable, 1), Line(SaleReturnDisposition.Damaged, 1)],
        }, "matched-parcel");
        inspection.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(inspection)).GetProperty("inspectedAtUtc").GetDateTime()
            .ShouldBeGreaterThanOrEqualTo(received.GetProperty("receivedAtUtc").GetDateTime());

        using var assignment = await Send("assign-refusal-loss", new AssignShippingRefusalLossRequest
        {
            LossBearer = RefusalLossBearer.Customer,
        }, "owner-loss-decision");
        assignment.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var read = await client.GetAsync(path + "/return-inspection", Token);
        read.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(read)).GetProperty("lossBearer").GetString().ShouldBe("Customer");

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.ShipmentReturns.IgnoreQueryFilters().SingleAsync(Token);
        stored.InspectedAtUtc.ShouldNotBeNull();
        stored.DecidedById.ShouldBe(stored.ReceivedById);
        stored.SaleReturnId.ShouldBeNull();
        var lines = await db.ShipmentReturnLines.IgnoreQueryFilters().ToListAsync(Token);
        lines.Sum(row => row.Quantity).ShouldBe(shipped);
        var damaged = lines.Single(row => row.Disposition == SaleReturnDisposition.Damaged);
        if (serialized)
        {
            damaged.ProductUnitIds.ShouldHaveSingleItem().ShouldBe(setup.UnitId!.Value);
            (await db.ProductUnits.IgnoreQueryFilters().SingleAsync(Token)).Status.ShouldBe(ProductUnitStatus.Sold);
        }

        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(Token)).Quantity.ShouldBe(0);
        (await db.StockMovements.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await db.ShippingEvents.IgnoreQueryFilters().CountAsync(row => row.EventType == ShippingEventKind.ReturnReceived, Token))
            .ShouldBe(1);
        (await db.ShippingCustomerEffects.IgnoreQueryFilters().SingleAsync(Token)).Kind.ShouldBe(ShippingCustomerEffectKind.CodAssigned);

        ShippingReturnPostingRequest Confirmation(decimal refund) => new()
        {
            MachineKey = setup.MachineKey, Reason = "Approve received refusal",
            Refund = new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = refund },
        };

        using var excessive = await Send("confirm-return", Confirmation(56m), "excessive-refusal-refund");
        excessive.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(excessive)).ShouldBe("sale_refund_invalid");
        (await db.SaleReturns.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();

        using var confirmed = await Send("confirm-return", Confirmation(55m), "confirm-refused-return");
        confirmed.StatusCode.ShouldBe(HttpStatusCode.OK);
        var posted = await BodyAsync(confirmed);
        posted.GetProperty("shipment").GetProperty("status").GetString().ShouldBe("Returned");
        posted.GetProperty("codReleased").GetDecimal().ShouldBe(shipped * 100m + 25m - 75m);
        posted.GetProperty("refusalCharge").GetDecimal().ShouldBe(20m);
        var saleReturn = posted.GetProperty("saleReturn");
        saleReturn.GetProperty("deliveryFeeRefund").GetDecimal().ShouldBe(25m);
        saleReturn.GetProperty("refundedAmount").GetDecimal().ShouldBe(55m);
        long saleReturnId = saleReturn.GetProperty("id").GetInt64();
        using var replay = await Send("confirm-return", Confirmation(55m), "confirm-refused-return");
        (await BodyAsync(replay)).GetProperty("saleReturn").GetProperty("id").GetInt64().ShouldBe(saleReturnId);
        using var duplicate = await Send("confirm-return", Confirmation(55m), "duplicate-refused-return");
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        db.ChangeTracker.Clear();
        (await db.ShipmentReturns.IgnoreQueryFilters().SingleAsync(Token)).SaleReturnId.ShouldBe(saleReturnId);
        var restoredLines = await db.ShipmentReturnLines.IgnoreQueryFilters().ToListAsync(Token);
        restoredLines.ShouldAllBe(line => line.SaleReturnLineId != null);
        var moves = await db.StockMovements.IgnoreQueryFilters().Where(row =>
            row.SourceId == saleReturnId && row.Type == StockMovementType.SaleReturnIn).ToListAsync(Token);
        moves.Where(row => row.Location == StockLocation.Goods).Sum(row => row.QuantityChange).ShouldBe(serialized ? 0 : 1);
        moves.Where(row => row.Location == StockLocation.Damaged).Sum(row => row.QuantityChange).ShouldBe(1);

        if (serialized)
        {
            var piece = await db.ProductUnits.IgnoreQueryFilters().SingleAsync(Token);
            piece.Status.ShouldBe(ProductUnitStatus.Defective);
            piece.Location.ShouldBe(StockLocation.Damaged);
            piece.UnitCost.ShouldBe(74.2345m);
        }

        (await db.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(0m);
        (await db.ShippingCustomerEffects.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(3);
        (await db.CarrierEntries.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(1);
        (await db.CarrierBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(-20m);
        using var profit = await client.GetAsync("/api/v1/reports/finance/profit", Token);
        profit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var pnl = await BodyAsync(profit);
        pnl.GetProperty("netProfit").GetDecimal().ShouldBe(0m);
        var shippingProfit = pnl.GetProperty("shipping");
        shippingProfit.GetProperty("recognizedDeliveryFees").GetDecimal().ShouldBe(0m);
        shippingProfit.GetProperty("refundedDeliveryFees").GetDecimal().ShouldBe(0m);
        shippingProfit.GetProperty("refusalCharges").GetDecimal().ShouldBe(20m);
        shippingProfit.GetProperty("outboundCosts").GetDecimal().ShouldBe(20m);
        shippingProfit.GetProperty("netImpact").GetDecimal().ShouldBe(0m);

        using var balanceReport = await client.GetAsync("/api/v1/reports/finance/balances", Token);
        balanceReport.StatusCode.ShouldBe(HttpStatusCode.OK);
        var position = await BodyAsync(balanceReport);
        position.GetProperty("carrierPayables").GetDecimal().ShouldBe(20m);
        position.GetProperty("delegatedCodOutstanding").GetDecimal().ShouldBe(0m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ready_shipment_cancellation_releases_cod_and_restores_stock_once(bool closedShift)
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var pair = await AddShippingPairAsync(client, "Cancellation carrier");
        var rate = await PublishShippingRateAsync(client, pair, 25m);
        using var sale = await PostAsync(client, ShippingSale(setup, pair, rate.Id,
            [new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = 50m }]), "unsent-shipment");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        var posted = await BodyAsync(sale);
        long invoiceId = posted.GetProperty("id").GetInt64();
        long shipmentId = posted.GetProperty("shipment").GetProperty("id").GetInt64();
        string path = $"/api/v1/shipping-orders/{shipmentId}";
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var shift = await db.Shifts.IgnoreQueryFilters().SingleAsync(row => row.Id == setup.ShiftId, Token);
        long currentShift = shift.Id;

        if (closedShift)
        {
            shift.Close(shift.CashierId, Factory.Clock.UtcNow, 50m, 50m);
            await db.SaveChangesAsync(Token);
            var next = Shift.Open(setup.BranchId, shift.TerminalId, shift.CashierId, Factory.Clock.UtcNow, 50m);
            db.Shifts.Add(next);
            await db.SaveChangesAsync(Token);
            currentShift = next.Id;
        }

        async Task<HttpResponseMessage> Cancel(string key)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path + (closedShift ? "/correct-before-dispatch" : "/cancel"))
            {
                Content = closedShift
                    ? JsonContent.Create(new ShippingReturnPostingRequest
                    {
                        MachineKey = setup.MachineKey, Reason = "Withdraw unsent shipment",
                        Refund = new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = 50m },
                    })
                    : JsonContent.Create(new CancelSaleRequest
                    {
                        MachineKey = setup.MachineKey, Reason = "Withdraw unsent shipment", ConfirmRefund = true,
                    }),
            };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        using var cancelled = await Cancel("unsent-correction");
        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK);
        var document = await BodyAsync(cancelled);
        document.GetProperty("refundedAmount").GetDecimal().ShouldBe(50m);
        using var replay = await Cancel("unsent-correction");
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(document.GetProperty("id").GetInt64());
        using var duplicate = await Cancel("unsent-duplicate");
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var dispatch = await client.PostAsJsonAsync(path + "/dispatch", new { }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        db.ChangeTracker.Clear();
        (await db.ShippingOrders.IgnoreQueryFilters().SingleAsync(Token)).Status.ShouldBe(ShippingStatus.Cancelled);
        (await db.ShippingEvents.IgnoreQueryFilters().CountAsync(row => row.EventType == ShippingEventKind.Cancelled, Token)).ShouldBe(1);
        var invoice = await db.SaleInvoices.IgnoreQueryFilters().SingleAsync(row => row.Id == invoiceId, Token);
        invoice.Status.ShouldBe(closedShift ? SaleInvoiceStatus.Posted : SaleInvoiceStatus.Cancelled);
        var release = await db.ShippingCustomerEffects.IgnoreQueryFilters()
            .SingleAsync(row => row.Kind == ShippingCustomerEffectKind.CodReleased, Token);
        release.SignedAmount.ShouldBe(75m);
        (await db.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(0m);
        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(Token)).Quantity.ShouldBe(2);
        (await db.CarrierEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        var payment = await db.CustomerPayments.IgnoreQueryFilters().SingleAsync(row => row.Direction == CustomerPaymentDirection.Refund, Token);
        payment.ShiftId.ShouldBe(currentShift);
        if (closedShift)
        {
            (await db.Shifts.IgnoreQueryFilters().SingleAsync(row => row.Id == setup.ShiftId, Token)).ExpectedCash.ShouldBe(50m);
            (await db.SaleReturns.IgnoreQueryFilters().SingleAsync(Token)).ShiftId.ShouldBe(currentShift);
        }
        else
        {
            (await db.SaleCancellations.IgnoreQueryFilters().SingleAsync(Token)).ShiftId.ShouldBe(currentShift);
        }
    }

    [Fact]
    public async Task Delivered_shipment_allows_partial_returns_and_refunds_delivery_only_once()
    {
        using var client = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var pair = await AddShippingPairAsync(client, "Post-delivery carrier");
        var rate = await PublishShippingRateAsync(client, pair, 25m);
        var draft = ShippingSale(setup, pair, rate.Id, []);
        using var sale = await PostAsync(client, new PostSaleRequest
        {
            MachineKey = setup.MachineKey, CustomerId = setup.CustomerId, ExpectedTotal = 225m,
            Lines = [Line(setup, 100m, 2)], Delivery = draft.Delivery,
        }, "delivered-return-sale");
        sale.StatusCode.ShouldBe(HttpStatusCode.Created);
        var posted = await BodyAsync(sale);
        long invoiceId = posted.GetProperty("id").GetInt64();
        long shipmentId = posted.GetProperty("shipment").GetProperty("id").GetInt64();
        string path = $"/api/v1/shipping-orders/{shipmentId}";
        using var dispatch = await client.PostAsJsonAsync(path + "/dispatch", new { }, Token);
        dispatch.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        long lineId = await db.SaleInvoiceLines.IgnoreQueryFilters().Where(row => row.InvoiceId == invoiceId)
            .Select(row => row.Id).SingleAsync(Token);

        async Task<HttpResponseMessage> Return(string key, bool refundDelivery)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path + "/return-after-delivery")
            {
                Content = JsonContent.Create(new SaleReturnRequest
                {
                    MachineKey = setup.MachineKey, InvoiceId = invoiceId, Reason = "Customer returned one item",
                    RefundDeliveryFee = refundDelivery, DeliveryRefundReason = "Approved shipping fee refund",
                    Lines = [new SaleReturnLineRequest
                    {
                        OriginalSaleLineId = lineId, Quantity = 1, Disposition = SaleReturnDisposition.Sellable, Reason = "Returned",
                    }],
                }),
            };
            request.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(request, Token);
        }

        using var inTransit = await Return("before-delivery", true);
        inTransit.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var delivery = await client.PostAsJsonAsync(path + "/deliver", new { codCollected = 225m }, Token);
        delivery.StatusCode.ShouldBe(HttpStatusCode.OK);

        using var first = await Return("partial-delivered-return", true);
        first.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(first)).GetProperty("totalCredit").GetDecimal().ShouldBe(125m);
        using var repeatedFee = await Return("repeat-delivery-fee", true);
        repeatedFee.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var second = await Return("remaining-delivered-return", false);
        second.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var extra = await Return("excess-delivered-return", false);
        extra.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        (await db.ShippingOrders.IgnoreQueryFilters().SingleAsync(Token)).Status.ShouldBe(ShippingStatus.Delivered);
        (await db.CarrierBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(200m);
        (await db.CarrierEntries.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
        (await db.ShippingCustomerEffects.IgnoreQueryFilters().SingleAsync(Token)).Kind.ShouldBe(ShippingCustomerEffectKind.CodAssigned);
        (await db.SaleReturns.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(2);
        (await db.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(-225m);
        using var profit = await client.GetAsync("/api/v1/reports/finance/profit", Token);
        profit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var pnl = await BodyAsync(profit);
        pnl.GetProperty("grossProfit").GetDecimal().ShouldBe(0m);
        pnl.GetProperty("netProfit").GetDecimal().ShouldBe(-25m);
        var shippingProfit = pnl.GetProperty("shipping");
        shippingProfit.GetProperty("recognizedDeliveryFees").GetDecimal().ShouldBe(25m);
        shippingProfit.GetProperty("refundedDeliveryFees").GetDecimal().ShouldBe(25m);
        shippingProfit.GetProperty("outboundCosts").GetDecimal().ShouldBe(25m);
        shippingProfit.GetProperty("netImpact").GetDecimal().ShouldBe(-25m);
        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(Token)).Quantity.ShouldBe(2);
    }

    private static PostSaleRequest ShippingSale(Checkout setup, ShippingRateSelection selection, long rateId,
        IReadOnlyList<PostSalePaymentRequest> payments) => new()
    {
        MachineKey = setup.MachineKey, CustomerId = setup.CustomerId, ExpectedTotal = 125m,
        Lines = [Line(setup, 100m)], Payments = payments,
        Delivery = new PostSaleDeliveryRequest
        {
            RecipientName = "Buyer", RecipientPhone = "01012345678", City = "Cairo", Address = "Delivery address",
            Shipping = new SaleShippingRateSelection
            {
                CompanyId = selection.CompanyId, GovernorateId = selection.GovernorateId, ExpectedRateId = rateId,
            },
        },
    };

    private static async Task<ShippingRateSelection> AddShippingPairAsync(HttpClient client, string name)
    {
        using var created = await client.PostAsJsonAsync("/api/v1/shipping-companies", new { name }, Token);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var company = (await created.Content.ReadFromJsonAsync<ShippingCompanyDetails>(Token)).ShouldNotBeNull();
        var governorates = (await client.GetFromJsonAsync<GovernorateDetails[]>("/api/v1/governorates", Token)).ShouldNotBeNull();
        return new ShippingRateSelection
        {
            CompanyId = company.Id,
            GovernorateId = governorates.Single(row => row.Code == "CAIRO").Id,
        };
    }

    private static async Task<ShippingRateDetails> PublishShippingRateAsync(
        HttpClient client, ShippingRateSelection selection, decimal amount)
    {
        using var response = await client.PostAsJsonAsync("/api/v1/shipping-rates", new PublishShippingRateRequest
        {
            CompanyId = selection.CompanyId, GovernorateId = selection.GovernorateId, Amount = amount,
        }, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<ShippingRateDetails>(Token)).ShouldNotBeNull();
    }

    private async Task<Checkout> ArrangeAsync(decimal price = 100m, int quantity = 2, int reserved = 0, bool serialTracked = false)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int branch = await context.Branches.Where(item => item.IsMain).Select(item => item.Id).SingleAsync(Token);
        int owner = await context.Users.Where(item => item.UserType == UserType.Owner).Select(item => item.Id).SingleAsync(Token);
        var shift = await AddShiftAsync(context, branch, owner, "checkout-terminal");
        var customer = new Customer
        {
            FullName = "Buyer", SearchName = "buyer", Phone = "01012345678", NormalizedPhone = "+201012345678",
        };
        var variant = new ProductVariant
        {
            Product = new Product { Name = "Item", IsSerialTracked = serialTracked, WarrantyDays = 30 },
            DisplayName = "Item", SalePrice = price, MinSalePrice = 50m, IsDefault = true,
        };
        context.AddRange(customer, variant);
        await context.SaveChangesAsync(Token);
        context.StockLevels.Add(new StockLevel
        {
            BranchId = branch, VariantId = variant.Id, Quantity = serialTracked ? 1 : quantity, ReservedQuantity = reserved,
        });
        context.VariantBranchCosts.Add(new VariantBranchCost
        {
            BranchId = branch, VariantId = variant.Id, AverageCost = 60.1234m, UpdatedAtUtc = Factory.Clock.UtcNow,
        });
        ProductUnit? unit = null;
        if (serialTracked)
        {
            unit = new ProductUnit
            {
                BranchId = branch, VariantId = variant.Id, Serial1 = "SALE-SERIAL-1", UnitCost = 74.2345m,
                Condition = ProductUnitCondition.New, Status = ProductUnitStatus.InStock, Location = StockLocation.Goods,
            };
            context.ProductUnits.Add(unit);
        }

        await context.SaveChangesAsync(Token);
        int cash = await context.PaymentMethods.Where(item => item.Kind == PaymentMethodKind.Cash)
            .Select(item => item.Id).SingleAsync(Token);
        int wallet = await context.PaymentMethods.Where(item => item.Kind == PaymentMethodKind.Wallet)
            .OrderBy(item => item.Id).Select(item => item.Id).FirstAsync(Token);
        return new Checkout(branch, shift.Id, "checkout-terminal", variant.Id, customer.Id, cash, wallet, unit?.Id);
    }

    private async Task<Shift> AddShiftAsync(AppDbContext context, int branch, int cashier, string machineKey)
    {
        var terminal = new Terminal { BranchId = branch, Name = machineKey, MachineKey = machineKey };
        context.Terminals.Add(terminal);
        await context.SaveChangesAsync(Token);
        var shift = Shift.Open(branch, terminal.Id, cashier, Factory.Clock.UtcNow, 0m);
        context.Shifts.Add(shift);
        await context.SaveChangesAsync(Token);
        return shift;
    }

    private static PostSaleLineRequest Line(Checkout setup, decimal price, int quantity = 1) => new()
    {
        VariantId = setup.VariantId, Quantity = quantity, ExpectedCatalogUnitPrice = price, ChargedUnitPrice = price,
    };

    private static PostSaleRequest AnonCash(Checkout setup, decimal price, int quantity = 1, string? reason = null) => new()
    {
        MachineKey = setup.MachineKey,
        ExpectedTotal = quantity * price,
        Lines = [Line(setup, price, quantity)],
        NegativeStockReason = reason,
        Payments = [new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = quantity * price }],
    };

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, PostSaleRequest body, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Sales) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);

        return await client.SendAsync(request, Token);
    }

    private sealed record Checkout(int BranchId, long ShiftId, string MachineKey, int VariantId, int CustomerId, int Cash, int Wallet, long? UnitId);
}
