using System.Net;
using System.Net.Http.Json;
using Elmahata.Domain.Identity;
using Elmahata.Infrastructure.Persistence;
using Elmahata.IntegrationTests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Shouldly;

namespace Elmahata.IntegrationTests;

[Collection(DatabaseTestGroup.Name)]
public sealed class EmployeeSalaryTermTests(ApiFactory factory) : CatalogTestBase(factory)
{
    [Fact]
    public async Task Registration_and_new_terms_preserve_salary_history()
    {
        const string url = "/api/v1/employees";
        using var owner = await OwnerClientAsync();
        int userId = await AddBranchStaffAsync();
        var first = new { UserId = userId, EffectiveMonth = "2026-01-01", MonthlySalary = 4000m, PayDay = 31 };

        using var created = await PostAsync(url, "employee-register", first);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        var employee = await BodyAsync(created);
        int employeeId = employee.GetProperty("id").GetInt32();
        employee.GetProperty("userId").GetInt32().ShouldBe(userId);
        employee.TryGetProperty("monthlySalary", out _).ShouldBeFalse();

        using var replay = await PostAsync(url, "employee-register", first);
        replay.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await BodyAsync(replay)).GetProperty("id").GetInt32().ShouldBe(employeeId);
        using var duplicate = await PostAsync(url, "employee-duplicate", first);
        duplicate.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        string termsUrl = $"{url}/{employeeId}/salary-terms";
        var second = new { EffectiveMonth = "2026-03-01", MonthlySalary = 4400m, PayDay = 25 };
        using var added = await PostAsync(termsUrl, "salary-change", second);
        added.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var backdated = await PostAsync(termsUrl, "salary-backdated", second with { EffectiveMonth = "2026-02-01" });
        backdated.StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await CodeAsync(backdated)).ShouldBe("salary_term_month_conflict");

        using var history = await owner.GetAsync(termsUrl, Token);
        history.EnsureSuccessStatusCode();
        var terms = (await BodyAsync(history)).EnumerateArray().ToArray();
        terms.Select(t => t.GetProperty("monthlySalary").GetDecimal()).ShouldBe(new[] { 4400m, 4000m });
        terms.Select(t => t.GetProperty("payDay").GetInt32()).ShouldBe(new[] { 25, 31 });

        using var list = await owner.GetAsync(url, Token);
        list.EnsureSuccessStatusCode();
        var listed = (await BodyAsync(list)).EnumerateArray().Single(e => e.GetProperty("id").GetInt32() == employeeId);
        listed.TryGetProperty("monthlySalary", out _).ShouldBeFalse();

        async Task<HttpResponseMessage> PostAsync(string path, string key, object body)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = JsonContent.Create(body) };
            request.Headers.Add("Idempotency-Key", key);
            return await owner.SendAsync(request, Token);
        }
    }

    private async Task<int> AddBranchStaffAsync()
    {
        await using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var branch = await db.Branches.IgnoreQueryFilters().SingleAsync(b => b.IsMain, Token);
        var user = new User
        {
            FullName = "Payroll Staff",
            UserName = "payroll-staff",
            UserType = UserType.DesktopStaff,
            BranchId = branch.Id,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync(Token);
        return user.Id;
    }
}
