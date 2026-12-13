using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using ClosedXML.Excel;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Payments;
using Elmahata.Application.Purchasing;
using Elmahata.Application.Sales;
using Elmahata.Application.Time;
using Elmahata.Domain.Catalog;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Finance;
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
    public async Task Cutover_requires_closed_shifts_and_keeps_legacy_receipts_separate_from_opening_and_new_cash()
    {
        const string historyUrl = "/api/v1/reports/finance/cutover-history";
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(startingBalance: 100m, openingCash: 0m);
        string activationUrl = $"/api/v1/cashbox/branches/{setup.BranchId}/activation";
        var counts = new
        {
            Reason = "Verified cash and wallet count",
            Drawers = new[] { new { setup.TerminalId, Balance = 20m } },
            Wallets = new[] { new { PaymentMethodId = setup.Wallet, Key = "cutover-wallet", Name = "Wallet", Balance = 10m } },
        };
        using var denied = await owner.PutAsJsonAsync(activationUrl, counts, Token);
        denied.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(denied)).ShouldBe("finance_open_shifts");
        using var legacyCash = await SendAsync(owner, Payments, "before-cutover-cash", Money(setup, setup.Cash, 20m));
        legacyCash.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var legacyWallet = await SendAsync(owner, Payments, "before-cutover-wallet", Money(setup, setup.Wallet, 10m));
        legacyWallet.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var preCutover = await owner.GetAsync(historyUrl, Token);
        preCutover.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(preCutover)).GetProperty("legacyEntries").GetProperty("totalCount").GetInt32().ShouldBe(2);

        using var close = await CloseAsync(owner, setup.ShiftId, 20m);
        close.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var activated = await owner.PutAsJsonAsync(activationUrl, counts, Token);
        activated.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var repeat = await owner.PutAsJsonAsync(activationUrl, counts, Token);
        repeat.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(repeat)).ShouldBe("finance_already_active");
        using var status = await owner.GetAsync(activationUrl, Token);
        status.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(status)).GetProperty("isActive").GetBoolean().ShouldBeTrue();

        using var shift = await owner.PostAsJsonAsync("/api/v1/shifts/open", new { setup.MachineKey, OpeningCash = 20m }, Token);
        shift.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var newCash = await SendAsync(owner, Payments, "after-cutover-cash", Money(setup, setup.Cash, 5m));
        newCash.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var response = await owner.GetAsync(historyUrl, Token);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = await BodyAsync(response);
        var historic = report.GetProperty("legacyEntries");
        historic.GetProperty("totalCount").GetInt32().ShouldBe(2);
        var oldRows = historic.GetProperty("items").EnumerateArray().ToArray();
        oldRows.Single(e => e.GetProperty("signedAmount").GetDecimal() == 20m)
            .GetProperty("drawerTerminalId").GetInt32().ShouldBe(setup.TerminalId);
        oldRows.Single(e => e.GetProperty("signedAmount").GetDecimal() == 10m)
            .GetProperty("drawerTerminalId").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        report.GetProperty("ledger").GetProperty("entries").GetProperty("totalCount").GetInt32().ShouldBe(3);
        report.GetProperty("openingFunding").GetDecimal().ShouldBe(30m);
        report.GetProperty("ledgerOperatingInflow").GetDecimal().ShouldBe(5m);

        using var restricted = ClientOf(await AddStaffAsync(UserType.DesktopStaff));
        using var unauthorized = await restricted.PutAsJsonAsync(activationUrl, counts, Token);
        unauthorized.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var excel = await owner.GetAsync(historyUrl + "/export/xlsx?pageSize=1", Token);
        excel.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var file = new MemoryStream(await excel.Content.ReadAsByteArrayAsync(Token));
        using var workbook = new XLWorkbook(file);
        workbook.Worksheet("السندات القديمة").LastRowUsed()!.RowNumber().ShouldBe(3);
        workbook.Worksheet("قيود دفتر الأموال").LastRowUsed()!.RowNumber().ShouldBe(4);
    }

    [Fact]
    public async Task Finance_documents_preserve_filters_totals_and_read_permissions()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        var accounts = await EnableLedgerAsync(setup, wallets: true);
        const string deposits = "/api/v1/cashbox/deposits";
        using var first = await SendAsync(owner, deposits, "report-deposit-one",
            new { AccountId = accounts[0], ShiftId = setup.ShiftId, Amount = 12.50m, Reason = "First deposit" });
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var second = await SendAsync(owner, deposits, "report-deposit-two",
            new { AccountId = accounts[0], ShiftId = setup.ShiftId, Amount = 7.25m, Reason = "Second deposit" });
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var wallet = await SendAsync(owner, deposits, "report-other-account",
            new { AccountId = accounts[1], Amount = 50m, Reason = "Excluded wallet" });
        wallet.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var scope = CreateScope();
        var calendar = await scope.ServiceProvider.GetRequiredService<IBusinessCalendarProvider>().GetAsync(Token);
        string periodDate = calendar.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        string filter = $"?accountId={accounts[0]}&period=day&periodDate={periodDate}&pageSize=1";
        const string url = "/api/v1/reports/finance/movements";
        using var screen = await owner.GetAsync(url + filter, Token);
        screen.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = await BodyAsync(screen);
        report.GetProperty("fromUtc").GetDateTime().ShouldBe(calendar.GetDayRange(calendar.Today).StartUtc);
        report.GetProperty("inflow").GetDecimal().ShouldBe(19.75m);
        report.GetProperty("entries").GetProperty("items").GetArrayLength().ShouldBe(1);

        using var excel = await owner.GetAsync(url + "/export/xlsx" + filter, Token);
        excel.StatusCode.ShouldBe(HttpStatusCode.OK);
        excel.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        using var stream = new MemoryStream(await excel.Content.ReadAsByteArrayAsync(Token));
        using var workbook = new XLWorkbook(stream);
        var details = workbook.Worksheet("الحركات");
        details.LastRowUsed()!.RowNumber().ShouldBe(3);
        details.Cell(2, 7).GetValue<decimal>().ShouldBe(7.25m);
        details.Cell(3, 7).GetValue<decimal>().ShouldBe(12.50m);
        workbook.Worksheet("الملخص").Cell(5, 2).GetValue<decimal>().ShouldBe(19.75m);

        using var pdf = await owner.GetAsync(url + "/export/pdf" + filter, Token);
        pdf.StatusCode.ShouldBe(HttpStatusCode.OK);
        pdf.Content.Headers.ContentType?.MediaType.ShouldBe("application/pdf");
        pdf.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("attachment");
        (await pdf.Content.ReadAsByteArrayAsync(Token)).AsSpan().StartsWith("%PDF"u8).ShouldBeTrue();
        using var print = await owner.GetAsync(url + "/print" + filter, Token);
        print.StatusCode.ShouldBe(HttpStatusCode.OK);
        print.Content.Headers.ContentDisposition?.DispositionType.ShouldBe("inline");
        (await print.Content.ReadAsByteArrayAsync(Token)).AsSpan().StartsWith("%PDF"u8).ShouldBeTrue();

        using var mixed = await owner.GetAsync(url + filter + "&fromUtc=2026-01-01T00:00:00Z", Token);
        mixed.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var viewer = await AddStaffAsync(UserType.DesktopStaff);
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.Users.Attach(viewer);
        viewer.BranchId = setup.BranchId;
        await db.SaveChangesAsync(Token);
        await SetPermissionAsync(viewer.Id, "Reports.Finance", PermissionEffect.Allow);
        await SetPermissionAsync(viewer.Id, "Reports.Employees", PermissionEffect.Allow);
        using var staff = ClientOf(viewer);
        using var allowedScreen = await staff.GetAsync(url + filter, Token);
        allowedScreen.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var forbiddenExport = await staff.GetAsync(url + "/export/xlsx" + filter, Token);
        forbiddenExport.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        await SetPermissionAsync(viewer.Id, "Reports.Export", PermissionEffect.Allow);
        using var allowedExport = await staff.GetAsync(url + "/export/xlsx" + filter, Token);
        allowedExport.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var forbiddenPrint = await staff.GetAsync(url + "/print" + filter, Token);
        forbiddenPrint.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var forbiddenPayroll = await staff.GetAsync("/api/v1/reports/finance/employees/export/xlsx", Token);
        forbiddenPayroll.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Payroll_installments_reconcile_with_the_statement_and_a_reversal_reopens_the_balance()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        var accounts = await EnableLedgerAsync(setup, wallets: true);
        using var drawerFund = await SendAsync(owner, "/api/v1/cashbox/deposits", "payroll-fund-drawer",
            new { AccountId = accounts[0], ShiftId = setup.ShiftId, Amount = 100m, Reason = "Fund drawer" });
        drawerFund.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var walletFund = await SendAsync(owner, "/api/v1/cashbox/deposits", "payroll-fund-wallet",
            new { AccountId = accounts[1], Amount = 100m, Reason = "Fund wallet" });
        walletFund.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var staff = new User
        {
            FullName = "Installment Staff", UserName = "installment-staff", UserType = UserType.DesktopStaff, BranchId = setup.BranchId,
        };
        db.Users.Add(staff);
        await db.SaveChangesAsync(Token);
        var today = new BusinessCalendar(Factory.Clock, dayStartHour: 0).Today;
        var month = new DateOnly(today.Year, today.Month, 1).AddMonths(-1);
        string period = month.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        using var registered = await SendAsync(owner, "/api/v1/employees", "installment-employee",
            new { UserId = staff.Id, EffectiveMonth = period, MonthlySalary = 100m, PayDay = 31 });
        registered.StatusCode.ShouldBe(HttpStatusCode.Created);
        int employeeId = (await BodyAsync(registered)).GetProperty("id").GetInt32();
        using var approval = await SendAsync(owner, "/api/v1/payroll", "installment-approval",
            new { EmployeeId = employeeId, SalaryMonth = period });
        approval.StatusCode.ShouldBe(HttpStatusCode.Created);
        long runId = (await BodyAsync(approval)).GetProperty("id").GetInt64();
        string runUrl = $"/api/v1/payroll/{runId}";
        string paymentsUrl = $"{runUrl}/payments";

        var first = new { AccountId = accounts[0], ShiftId = setup.ShiftId, Amount = 40m, Reason = "First installment" };
        using var paid = await SendAsync(owner, paymentsUrl, "installment-drawer", first);
        paid.StatusCode.ShouldBe(HttpStatusCode.Created);
        long paymentId = (await BodyAsync(paid)).GetProperty("id").GetInt64();
        using var replay = await SendAsync(owner, paymentsUrl, "installment-drawer", first);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(paymentId);

        using var partial = await owner.GetAsync(runUrl, Token);
        partial.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(partial)).GetProperty("remainingPayable").GetDecimal().ShouldBe(60m);
        var last = new { AccountId = accounts[1], Amount = 60m, Reason = "Second installment" };
        var competingPayment = SendAsync(owner, paymentsUrl, "installment-wallet-a", last);
        using var installmentB = await SendAsync(owner, paymentsUrl, "installment-wallet-b", last);
        using var installmentA = await competingPayment;
        var attempts = new[] { installmentA, installmentB };
        attempts.Count(r => r.StatusCode == HttpStatusCode.Created).ShouldBe(1);
        var denied = attempts.Single(r => r.StatusCode == HttpStatusCode.Conflict);
        (await CodeAsync(denied)).ShouldBe("payroll_payment_exceeds_remaining");
        using var settled = await owner.GetAsync(runUrl, Token);
        settled.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(settled)).GetProperty("remainingPayable").GetDecimal().ShouldBe(0m);

        string reverseUrl = $"{paymentsUrl}/{paymentId}/reverse";
        var reversal = new { ShiftId = setup.ShiftId, Reason = "Installment returned" };
        using var reversed = await SendAsync(owner, reverseUrl, "installment-reverse", reversal);
        reversed.StatusCode.ShouldBe(HttpStatusCode.Created);
        long reversalId = (await BodyAsync(reversed)).GetProperty("transactionId").GetInt64();
        using var duplicate = await SendAsync(owner, reverseUrl, "installment-reverse-repeat", reversal);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(duplicate)).ShouldBe("payroll_payment_already_reversed");

        string employeeUrl = $"/api/v1/employees/{employeeId}";
        using var advance = await SendAsync(owner, $"{employeeUrl}/advances", "installment-new-advance",
            new { AccountId = accounts[1], Amount = 15m, Reason = "Advance after approval" });
        advance.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var statement = await owner.GetAsync($"{employeeUrl}/statement", Token);
        statement.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = await BodyAsync(statement);
        report.GetProperty("remainingPayable").GetDecimal().ShouldBe(40m);
        report.GetProperty("outstandingAdvances").GetDecimal().ShouldBe(15m);
        report.GetProperty("salaryTerms").GetArrayLength().ShouldBe(1);
        var payrollMonth = report.GetProperty("payrollMonths").EnumerateArray().Single();
        payrollMonth.GetProperty("paidAmount").GetDecimal().ShouldBe(60m);
        var history = payrollMonth.GetProperty("payments").EnumerateArray().ToArray();
        history.Length.ShouldBe(2);
        history[0].GetProperty("reversalTransactionId").GetInt64().ShouldBe(reversalId);
        history[0].GetProperty("paidById").GetInt32().ShouldNotBe(staff.Id);

        var balances = await db.MoneyAccounts.IgnoreQueryFilters().Where(a => accounts.Contains(a.Id)).ToDictionaryAsync(a => a.Id, Token);
        balances[accounts[0]].Balance.ShouldBe(100m);
        balances[accounts[1]].Balance.ShouldBe(25m);
        var expense = await db.Expenses.IgnoreQueryFilters().SingleAsync(Token);
        expense.PayrollRunId.ShouldBe(runId);
        expense.SignedAmount.ShouldBe(100m);
        await VerifyPayrollReportsAsync(owner, staff, employeeId, accounts[1]);
        using var profit = await owner.GetAsync("/api/v1/reports/finance/profit", Token);
        profit.StatusCode.ShouldBe(HttpStatusCode.OK);
        var totals = await BodyAsync(profit);
        totals.GetProperty("branchExpenses").GetDecimal().ShouldBe(100m);
        totals.GetProperty("netProfit").GetDecimal().ShouldBe(-100m);
        totals.GetProperty("netMarginPercent").ValueKind.ShouldBe(System.Text.Json.JsonValueKind.Null);
        (await Group5ReconciliationTests.ReadIssuesAsync(db, Token)).ShouldBeEmpty();
    }

    private async Task VerifyPayrollReportsAsync(HttpClient owner, User staff, int employeeId, long walletId)
    {
        const string movements = "/api/v1/reports/finance/movements";
        string employees = $"/api/v1/reports/finance/employees?employeeId={Text(employeeId)}";
        using var wallet = await owner.GetAsync($"{movements}?accountId={walletId}&pageSize=1", Token);
        wallet.StatusCode.ShouldBe(HttpStatusCode.OK);
        var movementReport = await BodyAsync(wallet);
        movementReport.GetProperty("inflow").GetDecimal().ShouldBe(100m);
        movementReport.GetProperty("outflow").GetDecimal().ShouldBe(75m);
        movementReport.GetProperty("netMovement").GetDecimal().ShouldBe(25m);
        var page = movementReport.GetProperty("entries");
        page.GetProperty("totalCount").GetInt32().ShouldBe(3);
        page.GetProperty("items").GetArrayLength().ShouldBe(1);

        using var activity = await owner.GetAsync(employees, Token);
        activity.StatusCode.ShouldBe(HttpStatusCode.OK);
        var report = await BodyAsync(activity);
        var totals = report.GetProperty("totals");
        totals.GetProperty("advancesPaid").GetDecimal().ShouldBe(15m);
        totals.GetProperty("grossSalaryApproved").GetDecimal().ShouldBe(100m);
        totals.GetProperty("payrollPaid").GetDecimal().ShouldBe(100m);
        totals.GetProperty("payrollReturned").GetDecimal().ShouldBe(40m);
        var entries = report.GetProperty("entries").GetProperty("items");
        entries.GetArrayLength().ShouldBe(5);
        entries.EnumerateArray().ShouldAllBe(row => row.GetProperty("employeeId").GetInt32() == employeeId);

        await SetPermissionAsync(staff.Id, "Reports.Finance", PermissionEffect.Allow);
        await SetPermissionAsync(staff.Id, "Reports.Employees", PermissionEffect.Allow);
        using var restricted = ClientOf(staff);
        using var restrictedActivity = await restricted.GetAsync(employees, Token);
        restrictedActivity.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var restrictedLedger = await restricted.GetAsync(movements, Token);
        restrictedLedger.StatusCode.ShouldBe(HttpStatusCode.OK);
        var visible = await BodyAsync(restrictedLedger);
        visible.GetProperty("inflow").GetDecimal().ShouldBe(200m);
        visible.GetProperty("outflow").GetDecimal().ShouldBe(0m);
        visible.GetProperty("entries").GetProperty("totalCount").GetInt32().ShouldBe(2);

        using var otherBranch = await restricted.GetAsync($"{movements}?branchId={Text(staff.BranchId!.Value + 1)}", Token);
        otherBranch.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var invalidPeriod = await owner.GetAsync($"{movements}?fromUtc=2026-02-01T00:00:00Z&toUtcExclusive=2026-01-01T00:00:00Z", Token);
        invalidPeriod.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Employee_advance_is_reversible_only_before_any_salary_deduction(bool useWallet)
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        var accounts = await EnableLedgerAsync(setup, wallets: useWallet);
        long accountId = accounts[useWallet ? 1 : 0];
        long? shiftId = useWallet ? null : setup.ShiftId;
        using var funded = await SendAsync(owner, "/api/v1/cashbox/deposits", "advance-fund",
            new { AccountId = accountId, ShiftId = shiftId, Amount = 100m, Reason = "Fund advances" });
        funded.StatusCode.ShouldBe(HttpStatusCode.Created);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var staff = new User
        {
            FullName = "Advance Staff", UserName = "advance-staff", UserType = UserType.DesktopStaff, BranchId = setup.BranchId,
        };
        db.Users.Add(staff);
        await db.SaveChangesAsync(Token);

        using var registered = await SendAsync(owner, "/api/v1/employees", "advance-employee",
            new { UserId = staff.Id, EffectiveMonth = "2026-01-01", MonthlySalary = 2000m, PayDay = 31 });
        registered.StatusCode.ShouldBe(HttpStatusCode.Created);
        int employeeId = (await BodyAsync(registered)).GetProperty("id").GetInt32();
        string url = $"/api/v1/employees/{employeeId}/advances";
        var request = new { AccountId = accountId, ShiftId = shiftId, Amount = 25m, Reason = "Employee advance" };
        using var tooMuch = await SendAsync(owner, url, "advance-overdraft", request with { Amount = 101m });
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(tooMuch)).ShouldBe("finance_insufficient_funds");

        using var created = await SendAsync(owner, url, "advance-create", request);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var advance = await BodyAsync(created);
        long id = advance.GetProperty("id").GetInt64();
        long originalId = advance.GetProperty("transactionId").GetInt64();
        using var replay = await SendAsync(owner, url, "advance-create", request);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(id);

        var reversalRequest = new { ShiftId = shiftId, Reason = "Funds returned" };
        using var reversed = await SendAsync(owner, $"{url}/{id}/reverse", "advance-reverse", reversalRequest);
        reversed.StatusCode.ShouldBe(HttpStatusCode.Created);
        long reversalId = (await BodyAsync(reversed)).GetProperty("transactionId").GetInt64();
        using var duplicate = await SendAsync(owner, $"{url}/{id}/reverse", "advance-duplicate", reversalRequest);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(duplicate)).ShouldBe("advance_already_reversed");

        using var retained = await SendAsync(owner, url, "advance-retained", request with { Amount = 30m });
        retained.StatusCode.ShouldBe(HttpStatusCode.Created);
        long retainedId = (await BodyAsync(retained)).GetProperty("id").GetInt64();
        var term = await db.SalaryTerms.IgnoreQueryFilters().SingleAsync(t => t.EmployeeId == employeeId, Token);
        var month = new DateOnly(2026, 1, 1);
        var run = new PayrollRun
        {
            BranchId = setup.BranchId, EmployeeId = employeeId, SalaryTermId = term.Id, SalaryMonth = month,
            DueDate = PayrollRules.DueDate(month, term.PayDay), EmployeeNameSnapshot = staff.FullName, GrossSalary = 2000m,
            AdvanceDeducted = 10m, NetPayable = 1990m, Number = "ADVANCE-TEST", ApprovedAtUtc = Factory.Clock.UtcNow,
            ApprovedById = term.CreatedById,
        };
        db.PayrollRuns.Add(run);
        await db.SaveChangesAsync(Token);
        db.AdvanceDeductions.Add(new AdvanceDeduction
        {
            BranchId = setup.BranchId, PayrollRunId = run.Id, AdvanceId = retainedId, EmployeeId = employeeId, Amount = 10m,
        });
        await db.SaveChangesAsync(Token);
        using var denied = await SendAsync(owner, $"{url}/{retainedId}/reverse", "advance-deducted", reversalRequest);
        denied.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(denied)).ShouldBe("advance_has_deductions");

        using var history = await owner.GetAsync(url, Token);
        history.StatusCode.ShouldBe(HttpStatusCode.OK);
        var rows = (await BodyAsync(history)).EnumerateArray().ToArray();
        rows.Select(a => a.GetProperty("outstanding").GetDecimal()).ShouldBe(new[] { 20m, 0m });
        rows[1].GetProperty("reversalTransactionId").GetInt64().ShouldBe(reversalId);
        var entries = await db.MoneyEntries.IgnoreQueryFilters().Where(e => e.TransactionId == originalId || e.TransactionId == reversalId)
            .OrderBy(e => e.Id).ToListAsync(Token);
        entries.Select(e => e.SignedAmount).ShouldBe(new[] { -25m, 25m });
        entries.ShouldAllBe(e => e.AccountId == accountId && e.ShiftId == shiftId);
        (await db.MoneyAccounts.IgnoreQueryFilters().SingleAsync(a => a.Id == accountId, Token)).Balance.ShouldBe(70m);
        (await db.Expenses.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Expense_debits_the_selected_account_and_keeps_its_category_snapshot(bool useWallet)
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        var accounts = await EnableLedgerAsync(setup, wallets: useWallet);
        long accountId = accounts[useWallet ? 1 : 0];
        long? shiftId = useWallet ? null : setup.ShiftId;
        using var deposit = await SendAsync(owner, "/api/v1/cashbox/deposits", "expense-fund",
            new { AccountId = accountId, ShiftId = shiftId, Amount = 100m, Reason = "Fund expenses" });
        deposit.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var created = await SendAsync(owner, "/api/v1/expense-categories", "expense-category",
            new { Name = "Electricity" });
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        int categoryId = (await BodyAsync(created)).GetProperty("id").GetInt32();
        var request = new { CategoryId = categoryId, AccountId = accountId, ShiftId = shiftId, Amount = 25m, Reason = "Bill" };
        using var tooMuch = await SendAsync(owner, "/api/v1/expenses", "expense-too-much", request with { Amount = 101m });
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BodyAsync(tooMuch)).GetProperty("code").GetString().ShouldBe("finance_insufficient_funds");

        using var paid = await SendAsync(owner, "/api/v1/expenses", "expense-paid", request);
        paid.StatusCode.ShouldBe(HttpStatusCode.Created);
        var receipt = await BodyAsync(paid);
        receipt.GetProperty("signedAmount").GetDecimal().ShouldBe(25m);
        receipt.GetProperty("balanceAfter").GetDecimal().ShouldBe(75m);
        using var replay = await SendAsync(owner, "/api/v1/expenses", "expense-paid", request);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(receipt.GetProperty("id").GetInt64());
        using var archive = await owner.PutAsJsonAsync($"/api/v1/expense-categories/{categoryId}",
            new { Name = "Utilities", IsActive = false }, Token);
        archive.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var inactive = await SendAsync(owner, "/api/v1/expenses", "expense-inactive", request);
        inactive.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var systemId = await db.ExpenseCategories.IgnoreQueryFilters()
            .Where(c => c.BranchId == setup.BranchId && c.SystemKind == ExpenseKind.TransferFee).Select(c => c.Id).SingleAsync(Token);
        using var system = await SendAsync(owner, "/api/v1/expenses", "expense-system", request with { CategoryId = systemId });
        system.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var expense = await db.Expenses.IgnoreQueryFilters().SingleAsync(Token);
        expense.CategoryNameSnapshot.ShouldBe("Electricity");
        expense.ExpenseKind.ShouldBe(ExpenseKind.Direct);
        var entry = await db.MoneyEntries.IgnoreQueryFilters().SingleAsync(e => e.TransactionId == expense.MoneyTransactionId, Token);
        entry.SignedAmount.ShouldBe(-25m);
        entry.ShiftId.ShouldBe(shiftId);
        using var close = await CloseAsync(owner, setup.ShiftId, useWallet ? 0m : 75m);
        close.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(close)).GetProperty("expectedCash").GetDecimal().ShouldBe(useWallet ? 0m : 75m);

        var cutoff = Factory.Clock.UtcNow.AddMinutes(1);
        Factory.Clock.Advance(TimeSpan.FromMinutes(2));
        if (!useWallet)
        {
            var next = Shift.Open(setup.BranchId, setup.TerminalId, setup.CashierId, Factory.Clock.UtcNow, 75m);
            db.Shifts.Add(next);
            await db.SaveChangesAsync(Token);
            shiftId = next.Id;
        }

        var reverseRequest = new { ShiftId = shiftId, Reason = "Bill refunded" };
        string reverseUrl = $"/api/v1/expenses/{expense.Id}/reverse";
        using var reversed = await SendAsync(owner, reverseUrl, "expense-reverse", reverseRequest);
        reversed.StatusCode.ShouldBe(HttpStatusCode.Created);
        var correction = await BodyAsync(reversed);
        correction.GetProperty("reversalOfExpenseId").GetInt64().ShouldBe(expense.Id);
        correction.GetProperty("balanceAfter").GetDecimal().ShouldBe(100m);
        using var duplicate = await SendAsync(owner, reverseUrl, "expense-reverse-duplicate", reverseRequest);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var repeated = await SendAsync(owner, reverseUrl, "expense-reverse", reverseRequest);
        repeated.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(repeated)).GetProperty("id").GetInt64().ShouldBe(correction.GetProperty("id").GetInt64());

        using var report = await owner.GetAsync($"/api/v1/expenses?categoryId={categoryId}&pageSize=1", Token);
        report.EnsureSuccessStatusCode();
        var reportBody = await BodyAsync(report);
        reportBody.GetProperty("netAmount").GetDecimal().ShouldBe(0m);
        var reportCategory = reportBody.GetProperty("categories")[0];
        reportCategory.GetProperty("name").GetString().ShouldBe("Utilities");
        reportCategory.GetProperty("count").GetInt32().ShouldBe(2);
        var page = reportBody.GetProperty("entries");
        page.GetProperty("totalCount").GetInt32().ShouldBe(2);
        var row = page.GetProperty("items")[0];
        row.GetProperty("categoryName").GetString().ShouldBe("Electricity");
        row.GetProperty("signedAmount").GetDecimal().ShouldBe(-25m);
        row.GetProperty("accountId").GetInt64().ShouldBe(accountId);
        if (shiftId.HasValue)
        {
            row.GetProperty("shiftId").GetInt64().ShouldBe(shiftId.Value);
        }

        var boundary = Uri.EscapeDataString(cutoff.ToString("O", CultureInfo.InvariantCulture));
        using var originalPeriod = await owner.GetAsync($"/api/v1/expenses?categoryId={categoryId}&toUtcExclusive={boundary}", Token);
        originalPeriod.EnsureSuccessStatusCode();
        (await BodyAsync(originalPeriod)).GetProperty("netAmount").GetDecimal().ShouldBe(25m);
        using var reversalPeriod = await owner.GetAsync($"/api/v1/expenses?categoryId={categoryId}&fromUtc={boundary}", Token);
        reversalPeriod.EnsureSuccessStatusCode();
        (await BodyAsync(reversalPeriod)).GetProperty("netAmount").GetDecimal().ShouldBe(-25m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cashbox_reversal_returns_principal_and_recovers_the_fee_once(bool recoverTogether)
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        var accounts = await EnableLedgerAsync(setup, wallets: true);
        const string cashbox = "/api/v1/cashbox";
        using var deposit = await SendAsync(owner, cashbox + "/deposits", "reversal-fund",
            new { AccountId = accounts[0], setup.ShiftId, Amount = 100m, Reason = "Fund drawer" });
        deposit.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var transfer = await SendAsync(owner, cashbox + "/transfers", "reversal-transfer", new
        {
            FromAccountId = accounts[0], FromShiftId = setup.ShiftId, ToAccountId = accounts[1],
            Amount = 40m, FeeAmount = 2m, FeeAccountId = recoverTogether ? accounts[1] : accounts[0], Reason = "Transfer",
        });
        transfer.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(transfer)).GetProperty("id").GetInt64();
        string route = cashbox + $"/transactions/{id}";
        using var closed = await CloseAsync(owner, setup.ShiftId, recoverTogether ? 60m : 58m);
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var execution = Shift.Open(setup.BranchId, setup.TerminalId, setup.CashierId, Factory.Clock.UtcNow,
            recoverTogether ? 60m : 58m);
        db.Shifts.Add(execution);
        await db.SaveChangesAsync(Token);
        var request = new { FromShiftId = execution.Id, RecoverFee = recoverTogether, Reason = "Reverse transfer" };
        using var reverse = await SendAsync(owner, route + "/reverse", "reverse-principal", request);
        reverse.StatusCode.ShouldBe(HttpStatusCode.Created);
        var reversal = await BodyAsync(reverse);
        reversal.GetProperty("originalTransactionId").GetInt64().ShouldBe(id);
        using var replay = await SendAsync(owner, route + "/reverse", "reverse-principal", request);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(reversal.GetProperty("id").GetInt64());
        using var duplicate = await SendAsync(owner, route + "/reverse", "reverse-duplicate", request);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        var recovery = new { FromShiftId = execution.Id, Reason = "Provider refunded fee" };
        if (!recoverTogether)
        {
            var mid = await db.MoneyAccounts.IgnoreQueryFilters().Where(a => a.Id == accounts[0])
                .Select(a => a.Balance).SingleAsync(Token);
            mid.ShouldBe(98m);
            using var fee = await SendAsync(owner, route + "/fee-refund", "recover-fee", recovery);
            fee.StatusCode.ShouldBe(HttpStatusCode.Created);
        }

        using var duplicateFee = await SendAsync(owner, route + "/fee-refund", "recover-fee-duplicate", recovery);
        duplicateFee.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        var fees = await db.Expenses.IgnoreQueryFilters().Where(e => e.ExpenseKind == ExpenseKind.TransferFee)
            .OrderBy(e => e.Id).ToListAsync(Token);
        fees.Select(e => e.SignedAmount).ToArray().ShouldBe(new[] { 2m, -2m });
        fees[1].ReversalOfExpenseId.ShouldBe(fees[0].Id);
        (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(t => t.ReversalOfId == id, Token)).ShouldBe(1);
        var balances = await db.MoneyAccounts.IgnoreQueryFilters().ToDictionaryAsync(a => a.Id, a => a.Balance, Token);
        accounts.Select(accountId => balances[accountId]).ToArray().ShouldBe(new[] { 100m, 0m, 0m });
        using var executionClose = await CloseAsync(owner, execution.Id, 100m);
        executionClose.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Cashbox_transfer_replay_keeps_one_receipt_and_one_fee()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        var accounts = await EnableLedgerAsync(setup, wallets: true);
        const string cashbox = "/api/v1/cashbox";
        const string transfers = cashbox + "/transfers";
        using var deposit = await SendAsync(owner, cashbox + "/deposits", "transfer-fund",
            new { AccountId = accounts[0], setup.ShiftId, Amount = 100m, Reason = "Opening float" });
        deposit.StatusCode.ShouldBe(HttpStatusCode.Created);

        var order = new
        {
            FromAccountId = accounts[0], FromShiftId = setup.ShiftId, ToAccountId = accounts[1],
            Amount = 40m, FeeAmount = 2m, FeeAccountId = accounts[1], Reason = "Fund first wallet",
        };
        using var wrongPayer = await SendAsync(owner, transfers, "transfer-third-payer",
            order with { FeeAccountId = accounts[2] });
        wrongPayer.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        var firstRequest = SendAsync(owner, transfers, "transfer-cash-wallet", order);
        using var replay = await SendAsync(owner, transfers, "transfer-cash-wallet", order);
        using var first = await firstRequest;
        first.StatusCode.ShouldBe(HttpStatusCode.Created);
        var body = await BodyAsync(first);
        body.GetProperty("number").GetString()!.ShouldStartWith("MT-");
        body.GetProperty("entries").EnumerateArray().Select(e => e.GetProperty("signedAmount").GetDecimal())
            .ToArray().ShouldBe(new[] { -40m, 40m, -2m });
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(body.GetProperty("id").GetInt64());
        using var changed = await SendAsync(owner, transfers, "transfer-cash-wallet", order with { Amount = 41m });
        changed.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        using var second = await SendAsync(owner, transfers, "transfer-wallet-wallet", new
        {
            FromAccountId = accounts[1], ToAccountId = accounts[2], Amount = 10m,
            FeeAmount = 1m, FeeAccountId = accounts[1], Reason = "Fund second wallet",
        });
        second.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var third = await SendAsync(owner, transfers, "transfer-wallet-cash", new
        {
            FromAccountId = accounts[2], ToAccountId = accounts[0], ToShiftId = setup.ShiftId,
            Amount = 5m, Reason = "Return cash",
        });
        third.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var closed = await CloseAsync(owner, setup.ShiftId, 65m);
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(closed)).GetProperty("expectedCash").GetDecimal().ShouldBe(65m);
        using var refused = await SendAsync(owner, transfers, "transfer-after-close", order);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var balances = await db.MoneyAccounts.IgnoreQueryFilters().ToDictionaryAsync(a => a.Id, a => a.Balance, Token);
        accounts.Select(id => balances[id]).ToArray().ShouldBe(new[] { 65m, 27m, 5m });
        (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(t => t.Kind == MoneyTransactionKind.Transfer, Token))
            .ShouldBe(3);
        var fees = await db.Expenses.IgnoreQueryFilters().Where(e => e.ExpenseKind == ExpenseKind.TransferFee)
            .OrderBy(e => e.Id).Select(e => e.SignedAmount).ToArrayAsync(Token);
        fees.ShouldBe(new[] { 2m, 1m });
        using var report = await owner.GetAsync("/api/v1/expenses", Token);
        report.EnsureSuccessStatusCode();
        var reportBody = await BodyAsync(report);
        reportBody.GetProperty("netAmount").GetDecimal().ShouldBe(3m);
        var rows = reportBody.GetProperty("entries").GetProperty("items");
        rows.GetArrayLength().ShouldBe(2);
        rows.EnumerateArray().ShouldAllBe(row => row.GetProperty("accountId").GetInt64() == accounts[1]);
    }

    [Fact]
    public async Task Wallet_lifecycle_preserves_identity_and_requires_a_zero_balance_to_stop()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        await EnableLedgerAsync(setup, wallets: false);
        const string wallets = "/api/v1/wallets";
        var request = new { PaymentMethodId = setup.Wallet, WalletKey = "  Counter-1  ", Name = "Wallet one" };
        using var created = await SendAsync(owner, wallets, "wallet-create", request);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var details = await BodyAsync(created);
        long id = details.GetProperty("id").GetInt64();
        string methodName = details.GetProperty("paymentMethodName").GetString()!;
        details.GetProperty("walletKey").GetString().ShouldBe("Counter-1");
        details.GetProperty("balance").GetDecimal().ShouldBe(0m);

        using var replay = await SendAsync(owner, wallets, "wallet-create", request);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(id);
        using var duplicate = await SendAsync(owner, wallets, "wallet-duplicate", request);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var wrongType = await SendAsync(owner, wallets, "wallet-cash-method",
            new { PaymentMethodId = setup.Cash, WalletKey = "wrong", Name = "Cash" });
        wrongType.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        using var deposit = await SendAsync(owner, "/api/v1/cashbox/deposits", "wallet-fund",
            new { AccountId = id, Amount = 10m, Reason = "Wallet float" });
        deposit.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var fundedDisable = await owner.PutAsJsonAsync(wallets + $"/{id}",
            new { Name = "Wallet renamed", IsActive = false }, Token);
        fundedDisable.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        async Task<bool> DisableMethodAsync()
        {
            await using var scope = CreateScope();
            var service = scope.ServiceProvider.GetRequiredService<PaymentMethodService>();
            var result = await service.UpdateAsync(setup.Wallet,
                new() { Name = methodName, Kind = PaymentMethodKind.Wallet, IsActive = false }, Token);
            if (result.IsFailure)
            {
                result.Error.Code.ShouldBe("finance_method_has_active_wallets");
            }

            return result.IsSuccess;
        }

        (await DisableMethodAsync()).ShouldBeFalse();
        using var clear = await SendAsync(owner, "/api/v1/cashbox/withdrawals", "wallet-clear",
            new { AccountId = id, Amount = 10m, Reason = "Clear float" });
        clear.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var disabled = await owner.PutAsJsonAsync(wallets + $"/{id}",
            new { Name = "Wallet renamed", IsActive = false }, Token);
        disabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        var updated = await BodyAsync(disabled);
        updated.GetProperty("id").GetInt64().ShouldBe(id);
        updated.GetProperty("walletKey").GetString().ShouldBe("Counter-1");
        updated.GetProperty("paymentMethodId").GetInt32().ShouldBe(setup.Wallet);
        (await DisableMethodAsync()).ShouldBeTrue();

        using var refused = await owner.PutAsJsonAsync(wallets + $"/{id}",
            new { Name = "Wallet renamed", IsActive = true }, Token);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var activeList = await owner.GetAsync(wallets, Token);
        activeList.EnsureSuccessStatusCode();
        (await BodyAsync(activeList)).GetArrayLength().ShouldBe(0);
        using var archive = await owner.GetAsync(wallets + "?includeInactive=true", Token);
        archive.EnsureSuccessStatusCode();
        (await BodyAsync(archive))[0].GetProperty("name").GetString().ShouldBe("Wallet renamed");

        using var statement = await owner.GetAsync($"/api/v1/cashbox/accounts/{id}/statement", Token);
        statement.EnsureSuccessStatusCode();
        var body = await BodyAsync(statement);
        body.GetProperty("entries").GetProperty("totalCount").GetInt32().ShouldBe(2);
        body.GetProperty("closingBalance").GetDecimal().ShouldBe(0m);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cashbox_statement_and_manual_movements_preserve_the_signed_ledger(bool usePeriod)
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        var id = (await EnableLedgerAsync(setup, wallets: false)).Single();
        const string cashbox = "/api/v1/cashbox";
        var depositRequest = new { AccountId = id, setup.ShiftId, Amount = 100m, Reason = "Float" };
        using var deposit = await SendAsync(owner, cashbox + "/deposits", "cashbox-deposit", depositRequest);
        deposit.StatusCode.ShouldBe(HttpStatusCode.Created);
        var receipt = await BodyAsync(deposit);
        receipt.GetProperty("number").GetString()!.ShouldStartWith("MT-");
        using var replay = await SendAsync(owner, cashbox + "/deposits", "cashbox-deposit", depositRequest);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(receipt.GetProperty("id").GetInt64());

        var cutoff = Factory.Clock.UtcNow.AddMinutes(1);
        Factory.Clock.Advance(TimeSpan.FromMinutes(2));
        using var badShift = await SendAsync(owner, cashbox + "/withdrawals", "cashbox-missing-shift",
            new { AccountId = id, Amount = 10m, Reason = "Missing shift" });
        badShift.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var tooMuch = await SendAsync(owner, cashbox + "/withdrawals", "cashbox-insufficient",
            new { AccountId = id, setup.ShiftId, Amount = 101m, Reason = "Above balance" });
        tooMuch.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BodyAsync(tooMuch)).GetProperty("code").GetString().ShouldBe("finance_insufficient_funds");
        using var withdrawn = await SendAsync(owner, cashbox + "/withdrawals", "cashbox-withdraw",
            new { AccountId = id, setup.ShiftId, Amount = 35m, Reason = "Return float" });
        withdrawn.StatusCode.ShouldBe(HttpStatusCode.Created);

        using var list = await owner.GetAsync(cashbox + "/drawers", Token);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        var drawer = (await BodyAsync(list))[0];
        drawer.GetProperty("openShiftId").GetInt64().ShouldBe(setup.ShiftId);
        drawer.GetProperty("balance").GetDecimal().ShouldBe(65m);

        string start = Uri.EscapeDataString(cutoff.ToString("O", CultureInfo.InvariantCulture));
        string filter = usePeriod ? $"&fromUtc={start}" : string.Empty;
        using var statement = await owner.GetAsync(cashbox + $"/accounts/{id}/statement?pageSize=1" + filter, Token);
        statement.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await BodyAsync(statement);
        body.GetProperty("openingBalance").GetDecimal().ShouldBe(usePeriod ? 100m : 0m);
        body.GetProperty("inflow").GetDecimal().ShouldBe(usePeriod ? 0m : 100m);
        body.GetProperty("outflow").GetDecimal().ShouldBe(35m);
        body.GetProperty("closingBalance").GetDecimal().ShouldBe(65m);
        var page = body.GetProperty("entries");
        page.GetProperty("totalCount").GetInt32().ShouldBe(usePeriod ? 1 : 2);
        page.GetProperty("items")[0].GetProperty("signedAmount").GetDecimal().ShouldBe(-35m);

        using var closed = await CloseAsync(owner, setup.ShiftId, 65m);
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(closed)).GetProperty("expectedCash").GetDecimal().ShouldBe(65m);
    }

    [Theory]
    [InlineData(5, 7)]
    [InlineData(7, 5)]
    public async Task Drawer_count_adjustments_set_the_balance_and_do_not_repeat_in_expected_cash(int first, int second)
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        await EnableLedgerAsync(setup, wallets: false);
        using var closed = await CloseAsync(owner, setup.ShiftId, first, "Verified closing count");
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(closed)).GetProperty("expectedCash").GetDecimal().ShouldBe(0m);

        using var refused = await owner.PostAsJsonAsync("/api/v1/shifts/open",
            new { setup.MachineKey, OpeningCash = second }, Token);
        refused.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        using var opened = await owner.PostAsJsonAsync("/api/v1/shifts/open",
            new { setup.MachineKey, OpeningCash = second, Notes = "Verified opening count" }, Token);
        opened.StatusCode.ShouldBe(HttpStatusCode.Created);
        long next = (await BodyAsync(opened)).GetProperty("id").GetInt64();
        using var nextClosed = await CloseAsync(owner, next, second);
        nextClosed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(nextClosed)).GetProperty("expectedCash").GetDecimal().ShouldBe(second);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var entries = await db.MoneyEntries.IgnoreQueryFilters().OrderBy(e => e.Id).ToListAsync(Token);
        entries.Select(e => e.SignedAmount).ToArray().ShouldBe(new decimal[] { first, second - first });
        entries.Select(e => e.ShiftId).ToArray().ShouldBe(new long?[] { setup.ShiftId, next });
        (await db.MoneyAccounts.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(second);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Purchase_and_correction_write_their_linked_supplier_money_entries(bool cancel)
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(startingBalance: 60m, openingCash: 0m);
        await EnableLedgerAsync(setup, wallets: false);
        using var funded = await SendAsync(owner, Payments, "fund-purchase", Money(setup, setup.Cash, 60m));
        funded.StatusCode.ShouldBe(HttpStatusCode.Created);

        Factory.CurrentUser.IsAuthenticated = true;
        Factory.CurrentUser.HasAllBranchAccess = true;
        Factory.CurrentUser.UserId = setup.CashierId;
        await using var purchaseScope = CreateScope();
        var purchase = await purchaseScope.ServiceProvider.GetRequiredService<PurchaseInvoiceService>().CreateAsync(new()
        {
            BranchId = setup.BranchId, SupplierId = setup.SupplierId, PaidAtCreation = 40m,
            PaymentMethodId = setup.Cash, ShiftId = setup.ShiftId,
            Lines = [new() { VariantId = setup.VariantId, Quantity = 1, UnitCost = 40m }],
        }, Token);
        purchase.IsSuccess.ShouldBeTrue(purchase.Error?.Code);

        await using var returnScope = CreateScope();
        var db = returnScope.ServiceProvider.GetRequiredService<AppDbContext>();
        long? correctionPayment;
        if (cancel)
        {
            using var close = await CloseAsync(owner, setup.ShiftId, 20m);
            close.StatusCode.ShouldBe(HttpStatusCode.OK);
            var next = Shift.Open(setup.BranchId, setup.TerminalId, setup.CashierId, Factory.Clock.UtcNow, 20m);
            db.Shifts.Add(next);
            await db.SaveChangesAsync(Token);
            var cancelled = await returnScope.ServiceProvider.GetRequiredService<PurchaseInvoiceService>().CancelAsync(
                purchase.Value.Id, new() { Reason = "Cancelled the purchase", ShiftId = next.Id }, Token);
            cancelled.IsSuccess.ShouldBeTrue(cancelled.Error?.Code);
            correctionPayment = purchase.Value.SupplierPaymentId;
        }
        else
        {
            var returned = await returnScope.ServiceProvider.GetRequiredService<PurchaseReturnService>().CreateAsync(new()
            {
                PurchaseInvoiceId = purchase.Value.Id, RefundAmount = 40m, Reason = "Full refund",
                PaymentMethodId = setup.Cash, ShiftId = setup.ShiftId,
                Lines = [new() { PurchaseInvoiceLineId = purchase.Value.Lines.Single().Id, Quantity = 1 }],
            }, Token);
            returned.IsSuccess.ShouldBeTrue(returned.Error?.Code);
            correctionPayment = returned.Value.RefundPaymentId;
        }

        var headers = await db.MoneyTransactions.Where(t => t.Kind == MoneyTransactionKind.SupplierPayment)
            .OrderBy(t => t.Id).ToListAsync(Token);
        headers.Select(t => t.SupplierPaymentId).ToArray().ShouldBe(
            new[] { purchase.Value.SupplierPaymentId, correctionPayment });
        headers[1].SourceEvent.ShouldBe(cancel ? SupplierMoneyEvent.Voided : SupplierMoneyEvent.Posted);
        var amounts = await db.MoneyEntries.OrderBy(e => e.Id).Select(e => e.SignedAmount).ToArrayAsync(Token);
        amounts.ShouldBe(new[] { 60m, -40m, 40m });
    }

    [Fact]
    public async Task Active_drawer_uses_ledger_and_later_supplier_void_uses_execution_shift()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(openingCash: 0m);
        var accounts = await EnableLedgerAsync(setup, wallets: true);
        using var cashIn = await SendAsync(owner, SupplierPayments, "active-supplier-cash-in",
            SupplierMoney(setup, SupplierPaymentDirection.FromSupplier, setup.Cash, 60m));
        cashIn.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var cashOut = await SendAsync(owner, SupplierPayments, "active-supplier-cash-out",
            SupplierMoney(setup, SupplierPaymentDirection.ToSupplier, setup.Cash, 40m));
        cashOut.StatusCode.ShouldBe(HttpStatusCode.Created);
        long paymentId = (await BodyAsync(cashOut)).GetProperty("id").GetInt64();

        using var wallet = await SendAsync(owner, SupplierPayments, "active-supplier-wallet", new
        {
            setup.SupplierId, setup.ShiftId, Direction = (int)SupplierPaymentDirection.FromSupplier,
            PaymentMethodId = setup.Wallet, WalletAccountId = accounts[1], Amount = 10m,
        });
        wallet.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var closed = await CloseAsync(owner, setup.ShiftId, 20m);
        closed.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(closed)).GetProperty("expectedCash").GetDecimal().ShouldBe(20m);

        string url = SupplierPayments + $"/{paymentId}/void";
        using var missingShift = await SendAsync(owner, url, "active-void-missing-shift", new { Reason = "Cash returned" });
        missingShift.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var next = Shift.Open(setup.BranchId, setup.TerminalId, setup.CashierId, Factory.Clock.UtcNow, 20m);
        db.Shifts.Add(next);
        await db.SaveChangesAsync(Token);
        using var reversed = await SendAsync(owner, url, "active-void-new-shift", new { Reason = "Cash returned", ShiftId = next.Id });
        reversed.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var nextClose = await CloseAsync(owner, next.Id, 60m);
        nextClose.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(nextClose)).GetProperty("expectedCash").GetDecimal().ShouldBe(60m);

        var headers = await db.MoneyTransactions.IgnoreQueryFilters().Where(t => t.SupplierPaymentId == paymentId)
            .OrderBy(t => t.Id).ToListAsync(Token);
        headers.Count.ShouldBe(2);
        headers[0].SourceEvent.ShouldBe(SupplierMoneyEvent.Posted);
        headers[1].SourceEvent.ShouldBe(SupplierMoneyEvent.Voided);
        headers[1].ReversalOfId.ShouldBe(headers[0].Id);
        var reversal = await db.MoneyEntries.IgnoreQueryFilters().SingleAsync(e => e.TransactionId == headers[1].Id, Token);
        reversal.ShiftId.ShouldBe(next.Id);
        reversal.SignedAmount.ShouldBe(40m);
        using var original = await owner.GetAsync($"/api/v1/shifts/{setup.ShiftId}", Token);
        original.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(original)).GetProperty("expectedCash").GetDecimal().ShouldBe(20m);
    }

    [Fact]
    public async Task Split_sale_and_cancellation_mirror_each_payment_with_running_balances()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync();
        var accounts = await EnableLedgerAsync(setup, wallets: true);
        const string sales = "/api/v1/sale-invoices";
        using var sold = await SendAsync(owner, sales, "ledger-split-sale", new PostSaleRequest
        {
            MachineKey = setup.MachineKey,
            ExpectedTotal = 50m,
            Lines = [new() { VariantId = setup.VariantId, Quantity = 1, ExpectedCatalogUnitPrice = 50m }],
            Payments = [
                new() { PaymentMethodId = setup.Cash, Amount = 10m },
                new() { PaymentMethodId = setup.Wallet, Amount = 30m, WalletAccountId = accounts[2], WalletReference = "sale-wallet" },
                new() { PaymentMethodId = setup.Cash, Amount = 10m },
            ],
        });
        sold.StatusCode.ShouldBe(HttpStatusCode.Created);
        long invoice = (await BodyAsync(sold)).GetProperty("id").GetInt64();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var walletPayment = await db.CustomerPayments.IgnoreQueryFilters().SingleAsync(p =>
            p.InvoiceId == invoice && p.PaymentMethodId == setup.Wallet, Token);
        using var cancelled = await SendAsync(owner, sales + $"/{invoice}/cancel", "ledger-split-cancel",
            new CancelSaleRequest
            {
                MachineKey = setup.MachineKey, ConfirmRefund = true, Reason = "Correct split sale",
                WalletRefunds = [new() { PaymentId = walletPayment.Id, WalletAccountId = accounts[2], WalletReference = "cancel-wallet" }],
            });
        cancelled.StatusCode.ShouldBe(HttpStatusCode.OK);

        var entries = await db.MoneyEntries.IgnoreQueryFilters().OrderBy(e => e.Id).ToListAsync(Token);
        entries.Select(e => e.SignedAmount).ToArray().ShouldBe(new[] { 10m, 30m, 10m, -10m, -30m, -10m });
        entries.Select(e => e.BalanceAfter).ToArray().ShouldBe(new[] { 10m, 30m, 20m, 10m, 0m, 0m });
        entries.Select(e => e.AccountId).ToArray().ShouldBe(new[] { accounts[0], accounts[2], accounts[0],
            accounts[0], accounts[2], accounts[0] });
        var headers = await db.MoneyTransactions.IgnoreQueryFilters().OrderBy(t => t.Id).ToListAsync(Token);
        headers.Skip(3).Select(t => t.ReversalOfId).ToArray().ShouldBe(headers.Take(3).Select(t => (long?)t.Id).ToArray());
    }

    [Fact]
    public async Task Active_branch_records_one_cash_entry_per_receipt_and_links_its_reversal()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(startingBalance: 100m);
        var accounts = await EnableLedgerAsync(setup, wallets: false);

        using var receipt = await SendAsync(owner, Payments, "ledger-collect", Money(setup, setup.Cash, 30m));
        receipt.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(receipt)).GetProperty("id").GetInt64();
        using var replay = await SendAsync(owner, Payments, "ledger-collect", Money(setup, setup.Cash, 30m));
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(id);

        using var reversed = await SendAsync(owner, Payments + $"/{id}/void", "ledger-reverse",
            new { setup.MachineKey, Reason = "Reversed cash" });
        reversed.StatusCode.ShouldBe(HttpStatusCode.Created);
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var headers = await db.MoneyTransactions.IgnoreQueryFilters().OrderBy(t => t.Id).ToListAsync(Token);
        headers.Count.ShouldBe(2);
        headers[0].CustomerPaymentId.ShouldBe(id);
        headers[1].ReversalOfId.ShouldBe(headers[0].Id);
        var entries = await db.MoneyEntries.IgnoreQueryFilters().OrderBy(e => e.Id).ToListAsync(Token);
        entries.Select(e => e.SignedAmount).ToArray().ShouldBe(new[] { 30m, -30m });
        entries.ShouldAllBe(e => e.AccountId == accounts[0] && e.ShiftId == setup.ShiftId);
        (await db.MoneyAccounts.IgnoreQueryFilters().SingleAsync(Token)).Balance.ShouldBe(0m);
    }

    [Fact]
    public async Task Multiple_wallets_require_selection_and_refund_checks_the_chosen_balance()
    {
        using var owner = await OwnerClientAsync();
        var setup = await ArrangeAsync(startingBalance: -50m);
        var accounts = await EnableLedgerAsync(setup, wallets: true);

        object Request(long? walletAccountId) => new
        {
            setup.CustomerId, setup.MachineKey, PaymentMethodId = setup.Wallet,
            WalletAccountId = walletAccountId, Amount = 5m, Reason = "Credit refund",
        };

        using var ambiguous = await SendAsync(owner, Payments + "/refund", "ambiguous", Request(null));
        ambiguous.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BodyAsync(ambiguous)).GetProperty("code").GetString().ShouldBe("finance_account_unavailable");
        using var empty = await SendAsync(owner, Payments + "/refund", "empty", Request(accounts[1]));
        empty.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await BodyAsync(empty)).GetProperty("code").GetString().ShouldBe("finance_insufficient_funds");
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.CustomerPayments.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
        (await db.MoneyEntries.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
    }

    private async Task<long[]> EnableLedgerAsync(Drawer setup, bool wallets)
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.FinanceActivations.Add(new FinanceActivation
        {
            BranchId = setup.BranchId, ActivatedById = setup.CashierId,
            StartedAtUtc = Factory.Clock.UtcNow.AddMinutes(-1), Reason = "Ledger test fixture",
        });
        var accounts = new List<MoneyAccount>
        {
            new() { BranchId = setup.BranchId, TerminalId = setup.TerminalId, Kind = AccountKind.Drawer, Name = "Drawer" },
        };
        if (wallets)
        {
            foreach (string key in new[] { "first", "second" })
            {
                accounts.Add(new MoneyAccount
                {
                    BranchId = setup.BranchId, Kind = AccountKind.Wallet,
                    PaymentMethodId = setup.Wallet, Name = key, WalletKey = key,
                });
            }
        }

        db.MoneyAccounts.AddRange(accounts);
        await db.SaveChangesAsync(Token);
        return accounts.Select(a => a.Id).ToArray();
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

    private async Task<Drawer> ArrangeAsync(decimal startingBalance = 0m, decimal openingCash = 100m)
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
        var shift = Shift.Open(branch, terminal.Id, owner, Factory.Clock.UtcNow, openingCash);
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
