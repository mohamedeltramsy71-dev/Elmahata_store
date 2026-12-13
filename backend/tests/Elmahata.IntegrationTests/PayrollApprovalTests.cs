using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using Elmahata.Application.Time;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class PayrollApprovalTests(ApiFactory factory) : CatalogTestBase(factory)
{
    private const string Payroll = "/api/v1/payroll";

    [Fact]
    public async Task Approval_is_unique_and_allocates_only_eligible_advances_in_order()
    {
        using var owner = await OwnerClientAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int branchId = await db.Branches.IgnoreQueryFilters().Where(b => b.IsMain).Select(b => b.Id).SingleAsync(Token);
        int ownerId = await db.Users.Where(u => u.UserType == UserType.Owner).Select(u => u.Id).SingleAsync(Token);
        var calendar = new BusinessCalendar(Factory.Clock, dayStartHour: 0);
        var first = calendar.Today.AddDays(1 - calendar.Today.Day).AddMonths(-2);
        var second = first.AddMonths(1);
        var (employeeId, _) = await RegisterAsync(db, owner, branchId, first);
        var prior = calendar.GetDayRange(first.AddDays(1)).StartUtc;
        long reversed = await AddAdvanceAsync(db, branchId, employeeId, ownerId, prior, 1000m, reversed: true);
        long oldest = await AddAdvanceAsync(db, branchId, employeeId, ownerId, prior.AddDays(1), 2000m);
        long next = await AddAdvanceAsync(db, branchId, employeeId, ownerId, prior.AddDays(2), 5500m);
        long late = await AddAdvanceAsync(db, branchId, employeeId, ownerId, calendar.GetDayRange(second).StartUtc, 200m);
        int ledgerCount = await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token);

        using var early = await ApproveAsync(owner, employeeId, second, "approve-too-early");
        early.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(early)).ShouldBe("payroll_prior_month_pending");
        using var future = await PreviewAsync(owner, employeeId, second.AddMonths(2));
        future.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(future)).ShouldBe("payroll_not_due");

        using var initial = await PreviewAsync(owner, employeeId, first);
        initial.StatusCode.ShouldBe(HttpStatusCode.OK);
        var preview = await BodyAsync(initial);
        preview.GetProperty("dueDate").GetString().ShouldBe(MonthText(PayrollRules.DueDate(first, 31)));
        preview.GetProperty("netPayable").GetDecimal().ShouldBe(0m);
        preview.GetProperty("eligibleAdvanceRemaining").GetDecimal().ShouldBe(1500m);
        preview.GetProperty("allocations").EnumerateArray().Select(a => a.GetProperty("advanceId").GetInt64())
            .ShouldBe(new[] { oldest, next });

        var concurrent = ApproveAsync(owner, employeeId, first, "approve-first-a");
        using var attemptB = await ApproveAsync(owner, employeeId, first, "approve-first-b");
        using var attemptA = await concurrent;
        var responses = new[] { attemptA, attemptB };
        var approved = await BodyAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Created));
        long firstRunId = approved.GetProperty("id").GetInt64();
        (await CodeAsync(responses.Single(r => r.StatusCode == HttpStatusCode.Conflict))).ShouldBe("payroll_already_approved");
        string winningKey = attemptA.StatusCode == HttpStatusCode.Created ? "approve-first-a" : "approve-first-b";
        using var replay = await ApproveAsync(owner, employeeId, first, winningKey);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt64().ShouldBe(firstRunId);

        using var later = await PreviewAsync(owner, employeeId, second);
        later.StatusCode.ShouldBe(HttpStatusCode.OK);
        var secondPreview = await BodyAsync(later);
        secondPreview.GetProperty("advanceDeducted").GetDecimal().ShouldBe(1700m);
        secondPreview.GetProperty("netPayable").GetDecimal().ShouldBe(4300m);
        using var secondApproval = await ApproveAsync(owner, employeeId, second, "approve-second");
        secondApproval.StatusCode.ShouldBe(HttpStatusCode.Created);
        long secondRunId = (await BodyAsync(secondApproval)).GetProperty("id").GetInt64();

        using var history = await owner.GetAsync($"{Payroll}/{secondRunId}", Token);
        history.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await BodyAsync(history)).GetProperty("deductions").EnumerateArray()
            .Select(d => d.GetProperty("advanceId").GetInt64()).ShouldBe(new[] { next, late });
        var deductions = await db.AdvanceDeductions.IgnoreQueryFilters().Where(d => d.EmployeeId == employeeId)
            .OrderBy(d => d.PayrollRunId).ThenBy(d => d.AdvanceId).ToListAsync(Token);
        deductions.Select(d => d.Amount).ShouldBe(new[] { 2000m, 4000m, 1500m, 200m });
        deductions.ShouldNotContain(d => d.AdvanceId == reversed);

        var expenses = await db.Expenses.IgnoreQueryFilters().OrderBy(e => e.PayrollRunId).ToListAsync(Token);
        expenses.Select(e => e.PayrollRunId).ShouldBe(new long?[] { firstRunId, secondRunId });
        expenses.ShouldAllBe(e => e.ExpenseKind == ExpenseKind.Salary && e.SignedAmount == 6000m && e.MoneyTransactionId == null);
        (await db.MoneyTransactions.IgnoreQueryFilters().CountAsync(Token)).ShouldBe(ledgerCount);
        (await db.PayrollPayments.IgnoreQueryFilters().AnyAsync(Token)).ShouldBeFalse();
    }

    [Fact]
    public async Task Only_a_user_with_both_branches_can_deduct_a_transferred_employees_advance()
    {
        using var owner = await OwnerClientAsync();
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        int oldBranch = await db.Branches.IgnoreQueryFilters().Where(b => b.IsMain).Select(b => b.Id).SingleAsync(Token);
        int ownerId = await db.Users.Where(u => u.UserType == UserType.Owner).Select(u => u.Id).SingleAsync(Token);
        using var branch = await owner.PostAsJsonAsync("/api/v1/branches", new { Name = "New payroll branch" }, Token);
        branch.StatusCode.ShouldBe(HttpStatusCode.Created);
        int newBranch = (await BodyAsync(branch)).GetProperty("id").GetInt32();
        var calendar = new BusinessCalendar(Factory.Clock, dayStartHour: 0);
        var previous = calendar.Today.AddDays(1 - calendar.Today.Day).AddMonths(-2);
        var month = previous.AddMonths(1);
        var (employeeId, user) = await RegisterAsync(db, owner, oldBranch, previous);
        long advanceId = await AddAdvanceAsync(db, oldBranch, employeeId, ownerId, calendar.GetDayRange(month).StartUtc, 1000m);
        using var previousApproval = await ApproveAsync(owner, employeeId, previous, "approve-old-branch");
        previousApproval.StatusCode.ShouldBe(HttpStatusCode.Created);
        user.BranchId = newBranch;
        await db.SaveChangesAsync(Token);
        using var newTerms = await PostAsync(owner, $"/api/v1/employees/{employeeId}/salary-terms", "transferred-terms",
            new { EffectiveMonth = MonthText(month), MonthlySalary = 6000m, PayDay = 31 });
        newTerms.StatusCode.ShouldBe(HttpStatusCode.Created);

        await SetPermissionAsync(user.Id, "Payroll.View", PermissionEffect.Allow);
        await SetPermissionAsync(user.Id, "Payroll.Approve", PermissionEffect.Allow);
        using var branchStaff = ClientOf(user);
        using var restrictedPreview = await PreviewAsync(branchStaff, employeeId, month);
        restrictedPreview.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var restrictedApproval = await ApproveAsync(branchStaff, employeeId, month, "approve-local");
        restrictedApproval.StatusCode.ShouldBe(HttpStatusCode.Forbidden);

        using var approved = await ApproveAsync(owner, employeeId, month, "approve-new-branch");
        approved.StatusCode.ShouldBe(HttpStatusCode.Created);
        long id = (await BodyAsync(approved)).GetProperty("id").GetInt64();
        using var ownerRead = await owner.GetAsync($"{Payroll}/{id}", Token);
        ownerRead.StatusCode.ShouldBe(HttpStatusCode.OK);
        var run = await BodyAsync(ownerRead);
        run.GetProperty("branchId").GetInt32().ShouldBe(newBranch);
        run.GetProperty("deductions").EnumerateArray().Single().GetProperty("advanceId").GetInt64().ShouldBe(advanceId);
        using var localRead = await branchStaff.GetAsync($"{Payroll}/{id}", Token);
        localRead.StatusCode.ShouldBe(HttpStatusCode.OK);
        var localRun = await BodyAsync(localRead);
        localRun.GetProperty("advanceDeducted").GetDecimal().ShouldBe(1000m);
        localRun.GetProperty("deductions").GetArrayLength().ShouldBe(0);
    }

    private static async Task<(int EmployeeId, User User)> RegisterAsync(AppDbContext db, HttpClient owner, int branchId, DateOnly month)
    {
        var staff = new User
        {
            FullName = "Payroll Staff", UserName = "payroll-approval-staff", UserType = UserType.DesktopStaff, BranchId = branchId,
        };
        db.Users.Add(staff);
        await db.SaveChangesAsync(Token);
        using var registered = await PostAsync(owner, "/api/v1/employees", "payroll-employee",
            new { UserId = staff.Id, EffectiveMonth = MonthText(month), MonthlySalary = 6000m, PayDay = 31 });
        registered.StatusCode.ShouldBe(HttpStatusCode.Created);
        return ((await BodyAsync(registered)).GetProperty("id").GetInt32(), staff);
    }

    private static async Task<long> AddAdvanceAsync(AppDbContext db, int branchId, int employeeId, int ownerId,
        DateTime paidAtUtc, decimal amount, bool reversed = false)
    {
        var transaction = new MoneyTransaction
        {
            BranchId = branchId, Kind = MoneyTransactionKind.EmployeeAdvance, OccurredAtUtc = paidAtUtc, ActorId = ownerId,
        };
        db.MoneyTransactions.Add(transaction);
        await db.SaveChangesAsync(Token);
        var advance = new EmployeeAdvance
        {
            BranchId = branchId, EmployeeId = employeeId, Amount = amount, PaidAtUtc = paidAtUtc,
            MoneyTransactionId = transaction.Id, ApprovedById = ownerId, Reason = "Historical advance",
        };
        db.EmployeeAdvances.Add(advance);
        if (reversed)
        {
            db.MoneyTransactions.Add(new MoneyTransaction
            {
                BranchId = branchId, Kind = MoneyTransactionKind.Reversal, OccurredAtUtc = paidAtUtc.AddHours(1),
                ActorId = ownerId, ReversalOfId = transaction.Id,
            });
        }

        await db.SaveChangesAsync(Token);
        return advance.Id;
    }

    private static string MonthText(DateOnly date) => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static Task<HttpResponseMessage> PreviewAsync(HttpClient client, int employeeId, DateOnly month) =>
        client.GetAsync($"{Payroll}/preview?employeeId={Text(employeeId)}&salaryMonth={MonthText(month)}", Token);

    private static Task<HttpResponseMessage> ApproveAsync(HttpClient client, int employeeId, DateOnly month, string key) =>
        PostAsync(client, Payroll, key, new { EmployeeId = employeeId, SalaryMonth = MonthText(month) });

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string url, string key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key);
        return await client.SendAsync(request, Token);
    }
}
