using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Sales;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Sales;
using Elmahata.Domain.Shifts;
using Elmahata.Domain.Terminals;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class SaleCorrectionTests : CatalogTestBase
{
    private const string Sales = "/api/v1/sale-invoices";
    private const string Returns = "/api/v1/sale-returns";
    private const string Exchanges = "/api/v1/exchanges";

    public SaleCorrectionTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Partial_returns_recover_every_piastre_and_stop_at_the_original_quantity()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        long invoice = await SellAsync(owner, setup, quantity: 3, discount: 20m);
        long line = await LineIdAsync(invoice);
        decimal[] shares = [33.33m, 33.34m, 33.33m];

        for (int index = 0; index < shares.Length; index++)
        {
            using var response = await SendAsync(owner, Returns, $"partial-{index}",
                Return(setup, invoice, line, refund: shares[index]));
            response.StatusCode.ShouldBe(HttpStatusCode.Created);
            var body = await BodyAsync(response);
            body.GetProperty("totalCredit").GetDecimal().ShouldBe(shares[index]);
            body.GetProperty("refundedAmount").GetDecimal().ShouldBe(shares[index]);
        }

        using var fourth = await SendAsync(owner, Returns, "partial-4", Return(setup, invoice, line, refund: 1m));
        fourth.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.SaleReturnLines.IgnoreQueryFilters().SumAsync(item => item.NetRefund, Token)).ShouldBe(100m);
        (await db.SaleReturnLines.IgnoreQueryFilters().SumAsync(item => item.ReversedCost, Token)).ShouldBe(67.0002m);

        var today = Factory.Clock.UtcNow;
        using var movement = await owner.GetAsync(
            $"/api/v1/sale-movement?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}", Token);
        movement.StatusCode.ShouldBe(HttpStatusCode.OK);
        var row = (await BodyAsync(movement))[0];
        row.GetProperty("sold").GetInt64().ShouldBe(3);
        row.GetProperty("returned").GetInt64().ShouldBe(3);
        row.GetProperty("netQuantity").GetInt64().ShouldBe(0);
        row.GetProperty("knownNetCost").GetDecimal().ShouldBe(0m);
        using var profit = await owner.GetAsync(
            $"/api/v1/reports/finance/profit?from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}", Token);
        profit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var totals = await BodyAsync(profit);
        totals.GetProperty("netGoodsSales").GetDecimal().ShouldBe(0m);
        totals.GetProperty("knownCostOfGoods").GetDecimal().ShouldBe(0m);
        string period = $"from={today.AddDays(-1):yyyy-MM-dd}&to={today.AddDays(1):yyyy-MM-dd}";
        using var promotionReport = await owner.GetAsync($"/api/v1/reports/promotions?{period}&channel=Store", Token);
        promotionReport.StatusCode.ShouldBe(HttpStatusCode.OK, await promotionReport.Content.ReadAsStringAsync(Token));
        var discounts = await BodyAsync(promotionReport);
        discounts.GetProperty("issuedDiscount").GetDecimal().ShouldBe(20m);
        discounts.GetProperty("returnedDiscount").GetDecimal().ShouldBe(20m);
        discounts.GetProperty("remainingDiscount").GetDecimal().ShouldBe(0m);
        discounts.GetProperty("trackedGoodsNet").GetDecimal().ShouldBe(totals.GetProperty("netGoodsSales").GetDecimal());
        var allocation = discounts.GetProperty("allocations").GetProperty("items")[0];
        allocation.GetProperty("saleInvoiceId").GetInt64().ShouldBe(invoice);
        allocation.GetProperty("lineNo").GetInt32().ShouldBe(1);
        using var export = await owner.GetAsync($"/api/v1/reports/promotions/export/xlsx?{period}", Token);
        export.StatusCode.ShouldBe(HttpStatusCode.OK);
        export.Content.Headers.ContentType!.MediaType.ShouldBe("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(item => item.VariantId == setup.OriginalVariant, Token)).Quantity.ShouldBe(3);
    }

    [Fact]
    public async Task A_return_in_a_later_shift_can_clear_debt_without_a_cash_refund()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        long invoice = await SellAsync(owner, setup, knownCustomer: true, deferred: true);
        long line = await LineIdAsync(invoice);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        long originalShift = await db.SaleInvoices.IgnoreQueryFilters().Where(item => item.Id == invoice)
            .Select(item => item.ShiftId).SingleAsync(Token);

        using var close = await owner.PostAsJsonAsync($"/api/v1/shifts/{originalShift}/close", new { ActualCash = 0m }, Token);
        close.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var open = await owner.PostAsJsonAsync("/api/v1/shifts/open", new { MachineKey = setup.Machine, OpeningCash = 0m }, Token);
        open.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var returned = await SendAsync(owner, Returns, "later-return", new SaleReturnRequest
        {
            MachineKey = setup.Machine, InvoiceId = invoice, Reason = "Return against debt",
            Lines = [new SaleReturnLineRequest
            {
                OriginalSaleLineId = line, Quantity = 1, Disposition = SaleReturnDisposition.Sellable, Reason = "Returned item",
            }],
        });
        returned.StatusCode.ShouldBe(HttpStatusCode.Created);
        var result = await BodyAsync(returned);
        result.GetProperty("shiftId").GetInt64().ShouldNotBe(originalShift);
        result.GetProperty("refundedAmount").GetDecimal().ShouldBe(0m);
        (await db.CustomerPayments.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(0m);
    }

    [Fact]
    public async Task Returning_a_sold_serial_as_damaged_isolates_it_from_sellable_stock()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(serial: true);
        long invoice = await SellAsync(owner, setup);
        long line = await LineIdAsync(invoice);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        long sold = await db.SaleLineUnits.IgnoreQueryFilters().Where(item => item.SaleLineId == line)
            .Select(item => item.Id).SingleAsync(Token);

        var request = Return(setup, invoice, line, refund: 100m, damage: true, soldUnit: sold);
        var first = SendAsync(owner, Returns, "broken-device", request);
        var second = SendAsync(owner, Returns, "broken-duplicate", request);
        await Task.WhenAll(first, second);
        using var response = await first;
        using var duplicate = await second;
        new[] { response.StatusCode, duplicate.StatusCode }.ShouldBe(
            new[] { HttpStatusCode.Created, HttpStatusCode.Conflict }, ignoreOrder: true);

        var unit = await db.ProductUnits.IgnoreQueryFilters().SingleAsync(Token);
        unit.Status.ShouldBe(ProductUnitStatus.Defective);
        unit.Location.ShouldBe(StockLocation.Damaged);
        unit.SaleLineId.ShouldBeNull();
        var damaged = await db.DamagedStockLevels.IgnoreQueryFilters().SingleAsync(Token);
        damaged.Quantity.ShouldBe(1);
        damaged.CarryingCost.ShouldBe(52.3456m);
        using var inventory = await owner.GetAsync("/api/v1/reports/finance/inventory", Token);
        inventory.StatusCode.ShouldBe(HttpStatusCode.OK);
        var value = await BodyAsync(inventory);
        value.GetProperty("damagedQuantity").GetInt64().ShouldBe(1);
        value.GetProperty("damagedRecordedValue").GetDecimal().ShouldBe(52.3456m);
        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(item => item.VariantId == setup.OriginalVariant, Token)).Quantity.ShouldBe(0);
        var movement = await db.StockMovements.IgnoreQueryFilters().SingleAsync(item => item.Type == StockMovementType.SaleReturnIn, Token);
        movement.Location.ShouldBe(StockLocation.Damaged);
        movement.UnitCost.ShouldBe(52.3456m);

        using var transfer = await SendAsync(owner, $"/api/v1/serial-units/{unit.Id}/move", "move-damaged",
            new { To = StockLocation.Goods, Reason = "Invalid movement" });
        transfer.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Theory]
    [InlineData(80, 80, 0, 20)]
    [InlineData(100, 100, 0, 0)]
    [InlineData(130, 100, 30, 0)]
    public async Task Exchange_posts_only_the_difference(
        int replacementPrice, int offset, int collected, int refunded)
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(replacementPrice: replacementPrice, originalPrice: 100m);
        long invoice = await SellAsync(owner, setup);
        long line = await LineIdAsync(invoice);
        using var response = await SendAsync(owner, Exchanges, "exchange",
            Exchange(setup, invoice, line, replacementPrice, collected, refunded));
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await BodyAsync(response);
        body.GetProperty("offsetAmount").GetDecimal().ShouldBe((decimal)offset);
        body.GetProperty("paid").GetDecimal().ShouldBe((decimal)collected);
        body.GetProperty("refundedAmount").GetDecimal().ShouldBe((decimal)refunded);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var exchange = await db.Exchanges.IgnoreQueryFilters().SingleAsync(Token);
        var replacement = await db.SaleInvoices.IgnoreQueryFilters().SingleAsync(item => item.Id == exchange.ReplacementInvoiceId, Token);
        replacement.ExchangeOffsetAtPosting.ShouldBe((decimal)offset);
        replacement.DueAtPosting.ShouldBe(0m);
        var differences = await db.CustomerPayments.IgnoreQueryFilters().Where(item => item.ExchangeId == exchange.Id).ToListAsync(Token);
        if (collected + refunded == 0)
        {
            differences.ShouldBeEmpty();
        }
        else
        {
            var payment = differences.ShouldHaveSingleItem();
            payment.Purpose.ShouldBe(CustomerPaymentPurpose.ExchangeDifference);
            payment.Amount.ShouldBe((decimal)(collected + refunded));
            payment.Direction.ShouldBe(collected > 0 ? CustomerPaymentDirection.Receipt : CustomerPaymentDirection.Refund);
        }
    }

    [Fact]
    public async Task Missing_replacement_rolls_back_return_stock_credit_and_numbering()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(replacementQuantity: 0, replacementPrice: 100, originalPrice: 100m);
        long invoice = await SellAsync(owner, setup);
        long line = await LineIdAsync(invoice);
        using var response = await SendAsync(owner, Exchanges, "no-stock",
            Exchange(setup, invoice, line, price: 100, collected: 0, refunded: 0));
        response.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.SaleReturns.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.StockMovements.IgnoreQueryFilters().AnyAsync(item => item.Type == StockMovementType.SaleReturnIn, Token)).ShouldBeFalse();
        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(item => item.VariantId == setup.OriginalVariant, Token)).Quantity.ShouldBe(2);
        (await db.DocumentSequences.Where(item => item.DocType == Elmahata.Domain.Numbering.DocumentType.SaleReturn)
            .SingleAsync(Token)).LastNumber.ShouldBe(0L);
    }

    [Fact]
    public async Task Cancellation_on_the_original_open_shift_reverses_receipt_inventory_and_ledger()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        long invoice = await SellAsync(owner, setup, knownCustomer: true);
        string url = Sales + $"/{invoice}/cancel";
        using var refused = await SendAsync(owner, url, "cancel-without-proof",
            new CancelSaleRequest { MachineKey = setup.Machine, Reason = "Cashier correction" });
        refused.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        using var cancelled = await SendAsync(owner, url, "cancel",
            new CancelSaleRequest { MachineKey = setup.Machine, Reason = "Cashier correction", ConfirmRefund = true });
        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.SaleInvoices.IgnoreQueryFilters().SingleAsync(Token)).Status.ShouldBe(SaleInvoiceStatus.Cancelled);
        var receipts = await db.CustomerPayments.IgnoreQueryFilters().OrderBy(item => item.Id).ToListAsync(Token);
        receipts.Count.ShouldBe(2);
        receipts[1].ReversalOfPaymentId.ShouldBe(receipts[0].Id);
        receipts[1].Direction.ShouldBe(CustomerPaymentDirection.Refund);
        (await db.CustomerBranchBalances.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(0m);
        (await db.CustomerEntries.IgnoreQueryFilters().CountAsync(item => item.Kind == CustomerEntryKind.Reversal, Token)).ShouldBe(2);
        (await db.StockLevels.IgnoreQueryFilters().SingleAsync(item => item.VariantId == setup.OriginalVariant, Token)).Quantity.ShouldBe(3);
    }

    private async Task<Fixture> ArrangeAsync(bool serial = false, int replacementQuantity = 3, int replacementPrice = 130, decimal originalPrice = 40m)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int branch = await db.Branches.Where(item => item.IsMain).Select(item => item.Id).SingleAsync(Token);
        int owner = await db.Users.Where(item => item.UserType == UserType.Owner).Select(item => item.Id).SingleAsync(Token);
        var terminal = new Terminal { BranchId = branch, Name = "Sale corrections", MachineKey = "sale-corrections" };
        var customer = new Customer
        {
            FullName = "Buyer", SearchName = "buyer", Phone = "01012345678", NormalizedPhone = "+201012345678",
        };
        var original = new ProductVariant
        {
            Product = new Product { Name = "Original", IsSerialTracked = serial, ReturnDays = 14, ExchangeDays = 14 },
            DisplayName = "Original", IsDefault = true, SalePrice = serial ? 100m : originalPrice, MinSalePrice = 20m,
        };
        var replacement = new ProductVariant
        {
            Product = new Product { Name = "Replacement" },
            DisplayName = "Replacement", IsDefault = true, SalePrice = replacementPrice, MinSalePrice = 20m,
        };
        db.AddRange(terminal, customer, original, replacement);
        await db.SaveChangesAsync(Token);
        db.Shifts.Add(Shift.Open(branch, terminal.Id, owner, Factory.Clock.UtcNow, 0m));
        db.StockLevels.AddRange(
            new StockLevel { BranchId = branch, VariantId = original.Id, Quantity = serial ? 1 : 3 },
            new StockLevel { BranchId = branch, VariantId = replacement.Id, Quantity = replacementQuantity });
        db.VariantBranchCosts.Add(new VariantBranchCost
        {
            VariantId = original.Id, BranchId = branch, AverageCost = 22.3334m, UpdatedAtUtc = Factory.Clock.UtcNow,
        });
        ProductUnit? piece = null;
        if (serial)
        {
            piece = new ProductUnit
            {
                BranchId = branch, VariantId = original.Id, Serial1 = "RETURN-SERIAL", UnitCost = 52.3456m,
                Condition = ProductUnitCondition.New, Status = ProductUnitStatus.InStock, Location = StockLocation.Goods,
            };
            db.ProductUnits.Add(piece);
        }

        await db.SaveChangesAsync(Token);
        int cash = await db.PaymentMethods.Where(item => item.Kind == PaymentMethodKind.Cash).Select(item => item.Id).SingleAsync(Token);
        return new Fixture(terminal.MachineKey, customer.Id, original.Id, replacement.Id, cash, piece?.Id, original.SalePrice);
    }

    private static async Task<long> SellAsync(
        HttpClient owner, Fixture setup, int quantity = 1, decimal discount = 0m, bool knownCustomer = false, bool deferred = false)
    {
        decimal price = setup.Price;
        using var posted = await SendAsync(owner, Sales, "seed-sale", new PostSaleRequest
        {
            MachineKey = setup.Machine,
            CustomerId = knownCustomer ? setup.Customer : null,
            ExpectedTotal = price * quantity - discount,
            DiscountInput = discount,
            Lines = [new PostSaleLineRequest
            {
                VariantId = setup.OriginalVariant, ExpectedCatalogUnitPrice = price, Quantity = quantity,
                ProductUnitIds = setup.UnitId is long unit ? [unit] : null,
            }],
            Payments = deferred ? [] : [new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = price * quantity - discount }],
        });
        posted.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await BodyAsync(posted)).GetProperty("id").GetInt64();
    }

    private async Task<long> LineIdAsync(long invoice)
    {
        await using var scope = CreateScope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().SaleInvoiceLines.IgnoreQueryFilters()
            .Where(item => item.InvoiceId == invoice).Select(item => item.Id).SingleAsync(Token);
    }

    private static SaleReturnRequest Return(Fixture setup, long invoice, long line, decimal refund, bool damage = false, long? soldUnit = null) =>
        new()
        {
            MachineKey = setup.Machine, InvoiceId = invoice, Reason = "Customer return",
            Lines = [new SaleReturnLineRequest
            {
                OriginalSaleLineId = line, Quantity = 1, Reason = "Returned item",
                Disposition = damage ? SaleReturnDisposition.Damaged : SaleReturnDisposition.Sellable,
                SaleLineUnitIds = soldUnit is long id ? [id] : null,
            }],
            Refund = new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = refund },
        };

    private static PostExchangeRequest Exchange(Fixture setup, long invoice, long line, int price, int collected, int refunded) => new()
    {
        MachineKey = setup.Machine, InvoiceId = invoice, Reason = "Exchange",
        Lines = [new SaleReturnLineRequest
        {
            OriginalSaleLineId = line, Quantity = 1, Reason = "Replaced item", Disposition = SaleReturnDisposition.Sellable,
        }],
        Refund = refunded == 0 ? null : new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = refunded },
        Replacement = new PostSaleRequest
        {
            MachineKey = setup.Machine, ExpectedTotal = price,
            Lines = [new PostSaleLineRequest { VariantId = setup.ReplacementVariant, Quantity = 1, ExpectedCatalogUnitPrice = price }],
            Payments = collected == 0 ? [] : [new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = collected }],
        },
    };

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, string key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, Token);
    }

    private sealed record Fixture(string Machine, int Customer, int OriginalVariant, int ReplacementVariant, int Cash, long? UnitId, decimal Price);
}
