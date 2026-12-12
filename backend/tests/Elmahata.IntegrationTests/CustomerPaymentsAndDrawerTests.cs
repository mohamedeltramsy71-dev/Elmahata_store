using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Purchasing;
using Elmahata.Application.Sales;
using Elmahata.Application.Time;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Identity;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Purchasing;
using Elmahata.Domain.Sales;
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
public sealed class CustomerPaymentsAndDrawerTests : CatalogTestBase
{
    private const string Payments = "/api/v1/customer-payments";
    private const string SupplierPayments = "/api/v1/supplier-payments";

    public CustomerPaymentsAndDrawerTests(ApiFactory factory)
        : base(factory)
    {
    }

    [Fact]
    public async Task Collection_statement_and_later_reversal_follow_their_own_shifts()
    {
        var localCalendar = new BusinessCalendar(Factory.Clock, 0);
        var noon = localCalendar.GetDayRange(localCalendar.Today).StartUtc.AddHours(12);
        Factory.Clock.Advance(noon - Factory.Clock.UtcNow);
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(startingBalance: 100m);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var calendar = await scope.ServiceProvider.GetRequiredService<IBusinessCalendarProvider>().GetAsync(Token);
        var day = calendar.GetBusinessDate(Factory.Clock.UtcNow);

        using var excessive = await SendAsync(owner, Payments, "too-much", Money(setup, setup.Cash, 101m));
        excessive.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var cash = await SendAsync(owner, Payments, "cash", Money(setup, setup.Cash, 30m));
        using var wallet = await SendAsync(owner, Payments, "wallet", Money(setup, setup.Wallet, 20m));
        cash.StatusCode.ShouldBe(HttpStatusCode.Created);
        wallet.StatusCode.ShouldBe(HttpStatusCode.Created);
        long source = (await BodyAsync(cash)).GetProperty("id").GetInt64();
        using var replay = await SendAsync(owner, Payments, "cash", Money(setup, setup.Cash, 30m));
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(source);

        using var closed = await CloseAsync(owner, setup.ShiftId, 130m);
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(closed)).GetProperty("expectedCash").GetDecimal().ShouldBe(130m);

        Factory.Clock.Advance(TimeSpan.FromDays(1));
        using var nextOwner = ClientOf(await ReadyOwnerAsync());
        var next = Shift.Open(setup.BranchId, setup.TerminalId, setup.CashierId, Factory.Clock.UtcNow, 70m);
        context.Shifts.Add(next);
        await context.SaveChangesAsync(Token);

        string reverse = Payments + $"/{source}/void";
        using var reversed = await SendAsync(nextOwner, reverse, "reverse", new { setup.MachineKey, Reason = "Returned to customer" });
        reversed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var reversal = await BodyAsync(reversed);
        reversal.GetProperty("shiftId").GetInt64().ShouldBe(next.Id);
        reversal.GetProperty("reversalOfPaymentId").GetInt64().ShouldBe(source);
        reversal.GetProperty("balanceAfter").GetDecimal().ShouldBe(80m);

        using var duplicate = await SendAsync(nextOwner, reverse, "reverse-again", new { setup.MachineKey, Reason = "Duplicate" });
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var secondClose = await CloseAsync(nextOwner, next.Id, 40m);
        secondClose.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(secondClose)).GetProperty("expectedCash").GetDecimal().ShouldBe(40m);

        string date = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var previousDay = await nextOwner.GetAsync(
            $"/api/v1/customers/{setup.CustomerId}/statement?fromDate={date}&toDate={date}&pageSize=1", Token);
        previousDay.EnsureSuccessStatusCode();
        var statement = await BodyAsync(previousDay);
        statement.GetProperty("openingBalance").GetDecimal().ShouldBe(100m);
        statement.GetProperty("closingBalance").GetDecimal().ShouldBe(50m);
        statement.GetProperty("currentBalance").GetDecimal().ShouldBe(80m);
        statement.GetProperty("entries").GetProperty("totalCount").GetInt32().ShouldBe(2);
        statement.GetProperty("entries").GetProperty("items").GetArrayLength().ShouldBe(1);

        using var oldShift = await nextOwner.GetAsync($"/api/v1/shifts/{setup.ShiftId}", Token);
        oldShift.EnsureSuccessStatusCode();
        (await BodyAsync(oldShift)).GetProperty("expectedCash").GetDecimal().ShouldBe(130m);
    }

    [Fact]
    public async Task Credit_refund_is_capped_and_void_restores_the_credit()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(startingBalance: -50m);

        using var tooMuch = await SendAsync(owner, Payments + "/refund", "refund-too-much",
            Money(setup, setup.Cash, 51m, "Credit refund"));
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var refund = await SendAsync(owner, Payments + "/refund", "refund",
            Money(setup, setup.Cash, 20m, "Credit refund"));
        refund.StatusCode.ShouldBe(HttpStatusCode.Created);
        var refunded = await BodyAsync(refund);
        refunded.GetProperty("balanceAfter").GetDecimal().ShouldBe(-30m);
        long id = refunded.GetProperty("id").GetInt64();

        using var reversed = await SendAsync(owner, Payments + $"/{id}/void", "refund-reverse",
            new { setup.MachineKey, Reason = "Refund reversed" });
        reversed.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(reversed)).GetProperty("balanceAfter").GetDecimal().ShouldBe(-50m);

        using var closed = await CloseAsync(owner, setup.ShiftId, 100m);
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(closed)).GetProperty("expectedCash").GetDecimal().ShouldBe(100m);
    }

    [Fact]
    public async Task Supplier_cash_and_voids_contribute_once_and_never_rewrite_a_closed_drawer()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        using var paid = await SendAsync(owner, SupplierPayments, "supplier-out",
            SupplierMoney(setup, SupplierPaymentDirection.ToSupplier, setup.Cash, 40m));
        using var received = await SendAsync(owner, SupplierPayments, "supplier-in",
            SupplierMoney(setup, SupplierPaymentDirection.FromSupplier, setup.Cash, 10m));
        using var wallet = await SendAsync(owner, SupplierPayments, "supplier-wallet",
            SupplierMoney(setup, SupplierPaymentDirection.ToSupplier, setup.Wallet, 20m));
        paid.StatusCode.ShouldBe(HttpStatusCode.Created);
        received.StatusCode.ShouldBe(HttpStatusCode.Created);
        wallet.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using (var scope = CreateScope())
        {
            var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var method = await context.PaymentMethods.SingleAsync(item => item.Id == setup.Wallet, Token);
            method.Kind = PaymentMethodKind.Cash;
            await context.SaveChangesAsync(Token);
        }

        using var rejected = await CloseAsync(owner, setup.ShiftId, 100m);
        rejected.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var attempt = await owner.GetAsync($"/api/v1/shifts/{setup.ShiftId}", Token);
        attempt.EnsureSuccessStatusCode();
        (await BodyAsync(attempt)).GetProperty("closeAttempts")[0].GetProperty("expectedCash").GetDecimal().ShouldBe(70m);

        long outgoing = (await BodyAsync(paid)).GetProperty("id").GetInt64();
        using var voided = await SendAsync(owner, SupplierPayments + $"/{outgoing}/void", "supplier-open-void",
            new { Reason = "Returned cash before close" });
        voided.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var closed = await CloseAsync(owner, setup.ShiftId, 110m);
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(closed)).GetProperty("expectedCash").GetDecimal().ShouldBe(110m);

        long incoming = (await BodyAsync(received)).GetProperty("id").GetInt64();
        using var lateVoid = await SendAsync(owner, SupplierPayments + $"/{incoming}/void", "supplier-closed-void",
            new { Reason = "Recorded after close" });
        lateVoid.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var snapshot = await owner.GetAsync($"/api/v1/shifts/{setup.ShiftId}", Token);
        snapshot.EnsureSuccessStatusCode();
        (await BodyAsync(snapshot)).GetProperty("expectedCash").GetDecimal().ShouldBe(110m);

        using var latePayment = await SendAsync(owner, SupplierPayments, "supplier-after-close",
            SupplierMoney(setup, SupplierPaymentDirection.ToSupplier, setup.Cash, 1m));
        latePayment.StatusCode.ShouldBe(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Sale_and_shift_close_agree_on_whether_cash_entered_the_drawer()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var sale = SendAsync(owner, "/api/v1/sale-invoices", "closing-sale", new PostSaleRequest
        {
            MachineKey = setup.MachineKey,
            ExpectedTotal = 50m,
            Lines = [new PostSaleLineRequest { VariantId = setup.VariantId, Quantity = 1, ExpectedCatalogUnitPrice = 50m }],
            Payments = [new PostSalePaymentRequest { PaymentMethodId = setup.Cash, Amount = 50m }],
        });
        var close = CloseAsync(owner, setup.ShiftId, 100m, "Counted at close");
        await Task.WhenAll(sale, close);
        using var saleResponse = await sale;
        using var closeResponse = await close;
        closeResponse.StatusCode.ShouldBe(HttpStatusCode.OK);
        saleResponse.StatusCode.ShouldBeOneOf(HttpStatusCode.Created, HttpStatusCode.NotFound);

        bool posted = saleResponse.StatusCode == HttpStatusCode.Created;
        (await BodyAsync(closeResponse)).GetProperty("expectedCash").GetDecimal().ShouldBe(posted ? 150m : 100m);
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await context.CustomerPayments.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(posted ? 1 : 0);
    }

    private async Task<Drawer> ArrangeAsync(decimal startingBalance = 0m)
    {
        await using var scope = CreateScope();
        var context = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int branch = await context.Branches.Where(item => item.IsMain).Select(item => item.Id).SingleAsync(Token);
        int owner = await context.Users.Where(item => item.UserType == UserType.Owner).Select(item => item.Id).SingleAsync(Token);
        var terminal = new Terminal { BranchId = branch, Name = "Drawer", MachineKey = "drawer-terminal" };
        var customer = new Customer
        {
            FullName = "Account customer", SearchName = "account customer",
            Phone = "01012345678", NormalizedPhone = "+201012345678",
        };
        var supplier = new Supplier { Kind = SupplierKind.Company, Name = "Drawer supplier" };
        var variant = new ProductVariant
        {
            Product = new Product { Name = "Cashier item" }, IsDefault = true,
            DisplayName = "Cashier item", SalePrice = 50m, MinSalePrice = 25m,
        };
        context.AddRange(terminal, customer, supplier, variant);
        await context.SaveChangesAsync(Token);
        var shift = Shift.Open(branch, terminal.Id, owner, Factory.Clock.UtcNow, 100m);
        context.Shifts.Add(shift);
        context.StockLevels.Add(new StockLevel { BranchId = branch, VariantId = variant.Id, Quantity = 2 });
        await context.SaveChangesAsync(Token);
        if (startingBalance != 0m)
        {
            await SeedBalanceAsync(context, shift, customer.Id, startingBalance);
        }

        int cash = await context.PaymentMethods.Where(item => item.Kind == PaymentMethodKind.Cash)
            .Select(item => item.Id).SingleAsync(Token);
        int wallet = await context.PaymentMethods.Where(item => item.Kind == PaymentMethodKind.Wallet)
            .OrderBy(item => item.Id).Select(item => item.Id).FirstAsync(Token);
        return new Drawer(branch, shift.Id, terminal.Id, terminal.MachineKey, owner, customer.Id, supplier.Id, variant.Id, cash, wallet);
    }

    private async Task SeedBalanceAsync(AppDbContext context, Shift shift, int customerId, decimal startingBalance)
    {
        DateTime earlier = Factory.Clock.UtcNow.AddDays(-2);
        decimal total = Math.Abs(startingBalance);
        var invoice = new SaleInvoice
        {
            BranchId = shift.BranchId, ShiftId = shift.Id, PostedById = shift.CashierId, CustomerId = customerId,
            Number = "SEED-SALE", PostedAtUtc = earlier, GrossGoods = total, GoodsNet = total, Total = total,
            PaidAtPosting = startingBalance < 0m ? total : 0m, DueAtPosting = Math.Max(0m, startingBalance),
        };
        var balance = new CustomerBranchBalance
        {
            CustomerId = customerId, BranchId = shift.BranchId, Balance = startingBalance, UpdatedAtUtc = earlier,
        };
        context.AddRange(invoice, balance);
        await context.SaveChangesAsync(Token);

        long? returnId = null;
        if (startingBalance < 0m)
        {
            var ret = new SaleReturn
            {
                BranchId = shift.BranchId, ShiftId = shift.Id, PostedById = shift.CashierId, CustomerId = customerId,
                Number = "SEED-RETURN", PostedAtUtc = earlier, OriginalInvoiceId = invoice.Id,
                GoodsRefund = total, TotalCredit = total, Reason = "Prior credit",
            };
            context.SaleReturns.Add(ret);
            await context.SaveChangesAsync(Token);
            returnId = ret.Id;
        }

        context.CustomerEntries.Add(new CustomerEntry
        {
            CustomerId = customerId, BranchId = shift.BranchId, CreatedById = shift.CashierId, OccurredAtUtc = earlier,
            Kind = returnId.HasValue ? CustomerEntryKind.Return : CustomerEntryKind.Sale,
            SignedAmount = startingBalance, BalanceAfter = startingBalance,
            SaleInvoiceId = returnId.HasValue ? null : invoice.Id, SaleReturnId = returnId,
        });
        await context.SaveChangesAsync(Token);
    }

    private static object Money(Drawer setup, int method, decimal amount, string? reason = null) =>
        new { setup.CustomerId, setup.MachineKey, PaymentMethodId = method, Amount = amount, Reason = reason };

    private static CreateSupplierPaymentRequest SupplierMoney(
        Drawer setup, SupplierPaymentDirection direction, int method, decimal amount) => new()
    {
        SupplierId = setup.SupplierId, ShiftId = setup.ShiftId, Direction = direction, PaymentMethodId = method, Amount = amount,
    };

    private static Task<HttpResponseMessage> CloseAsync(HttpClient client, long shift, decimal actual, string? notes = null) =>
        client.PostAsJsonAsync($"/api/v1/shifts/{shift}/close", new { ActualCash = actual, Notes = notes }, Token);

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string path, string key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, Token);
    }

    private sealed record Drawer(
        int BranchId, long ShiftId, int TerminalId, string MachineKey, int CashierId,
        int CustomerId, int SupplierId, int VariantId, int Cash, int Wallet);
}
