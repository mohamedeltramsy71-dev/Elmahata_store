using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class EmployeeService(IAppDbContext db, ICurrentUser actor, IClock clock, IUserLock users,
    IFinanceRowLocks locks, PermissionService permissions, StockBranchResolver branches,
    ISaveConflictDetector conflicts, IActivityLogger activity)
{
    private static readonly Error Missing = Error.NotFound("الموظف غير موجود.", "employee_not_found");
    private static readonly Error InvalidTerms = Error.Validation("اختر أول يوم من الشهر وراتبًا موجبًا ويوم قبض من 1 إلى 31.");

    public async Task<Result<IReadOnlyList<EmployeeDetails>>> ListAsync(int? branchId, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<IReadOnlyList<EmployeeDetails>>.Failure(branch.Error);
        }

        var rows = await (from employee in db.Employees.AsNoTracking()
                          join user in db.Users.AsNoTracking() on employee.UserId equals user.Id
                          where db.SalaryTerms.Any(t => t.EmployeeId == employee.Id && t.BranchId == branch.Value)
                          orderby user.FullName, employee.Id
                          select new EmployeeDetails(employee.Id, user.Id, user.FullName, employee.IsActive)).ToListAsync(token);
        return Result<IReadOnlyList<EmployeeDetails>>.Success(rows);
    }

    public async Task<Result<IReadOnlyList<SalaryTermDetails>>> TermsAsync(int employeeId, CancellationToken token)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId, token))
        {
            return Result<IReadOnlyList<SalaryTermDetails>>.Failure(Missing);
        }

        var rows = await db.SalaryTerms.AsNoTracking().Where(t => t.EmployeeId == employeeId)
            .OrderByDescending(t => t.EffectiveMonth)
            .Select(t => new SalaryTermDetails(t.Id, t.EmployeeId, t.BranchId, t.EffectiveMonth,
                t.MonthlySalary, t.PayDay, t.CreatedById, t.CreatedAtUtc)).ToListAsync(token);
        return Result<IReadOnlyList<SalaryTermDetails>>.Success(rows);
    }

    public async Task<Result<EmployeeDetails>> CreateAsync(CreateEmployeeRequest request, CancellationToken token)
    {
        if (!ValidTerms(request) || request.UserId <= 0)
        {
            return Result<EmployeeDetails>.Failure(InvalidTerms);
        }

        var userId = actor.UserId ?? throw new InvalidOperationException("Registering employees requires a signed-in actor.");
        var access = await permissions.GetAccessAsync(userId, token);
        if (access?.Has("Employees.ManageSalary") != true)
        {
            return Result<EmployeeDetails>.Failure(Error.Forbidden("تسجيل أول شرط مرتب يتطلب صلاحية إدارة المرتبات."));
        }

        await users.AcquireAsync(request.UserId, token);
        var user = await ReadStaffAsync(request.UserId, token);
        if (user?.BranchId is not int branchId)
        {
            return Result<EmployeeDetails>.Failure(StaffUnavailable());
        }

        if (await db.Employees.IgnoreQueryFilters().AnyAsync(e => e.UserId == user.Id, token))
        {
            return Result<EmployeeDetails>.Failure(DuplicateEmployee());
        }

        var employee = new Employee { UserId = user.Id };
        db.Employees.Add(employee);
        try
        {
            await db.SaveChangesAsync(token);
        }
        catch (DbUpdateException e) when (conflicts.Detect(e) == SaveConflict.DuplicateValue)
        {
            return Result<EmployeeDetails>.Failure(DuplicateEmployee());
        }

        db.SalaryTerms.Add(NewTerm(employee.Id, branchId, userId, request));
        Record(ActivityActions.EmployeeRegistered, employee.Id, branchId, userId, request);
        await db.SaveChangesAsync(token);
        return Result<EmployeeDetails>.Success(new(employee.Id, user.Id, user.FullName, employee.IsActive));
    }

    public async Task<Result<SalaryTermDetails>> AddTermsAsync(int employeeId, SalaryTermRequest request, CancellationToken token)
    {
        if (!ValidTerms(request))
        {
            return Result<SalaryTermDetails>.Failure(InvalidTerms);
        }

        int? staffId = await db.Employees.AsNoTracking().Where(e => e.Id == employeeId && e.IsActive)
            .Select(e => (int?)e.UserId).SingleOrDefaultAsync(token);
        if (staffId is not int id)
        {
            return Result<SalaryTermDetails>.Failure(Missing);
        }

        await users.AcquireAsync(id, token);
        var staff = await ReadStaffAsync(id, token);
        if (staff?.BranchId is not int branchId)
        {
            return Result<SalaryTermDetails>.Failure(StaffUnavailable());
        }

        var employee = await locks.EmployeeAsync(employeeId, token);
        if (!employee.IsActive)
        {
            return Result<SalaryTermDetails>.Failure(Missing);
        }

        var month = request.EffectiveMonth!.Value;
        if (await db.SalaryTerms.IgnoreQueryFilters().AnyAsync(t =>
                t.EmployeeId == employeeId && t.EffectiveMonth >= month, token)
            || await db.PayrollRuns.IgnoreQueryFilters().AnyAsync(r =>
                r.EmployeeId == employeeId && r.SalaryMonth >= month, token))
        {
            return Result<SalaryTermDetails>.Failure(Error.Conflict(
                "شهر الشرط الجديد يجب أن يلي الشروط والاستحقاقات المسجلة.", "salary_term_month_conflict"));
        }

        var userId = actor.UserId ?? throw new InvalidOperationException("Salary changes require a signed-in actor.");
        var term = NewTerm(employeeId, branchId, userId, request);
        db.SalaryTerms.Add(term);
        Record(ActivityActions.SalaryTermAdded, employeeId, branchId, userId, request);
        await db.SaveChangesAsync(token);
        return Result<SalaryTermDetails>.Success(new(term.Id, term.EmployeeId, term.BranchId, term.EffectiveMonth,
            term.MonthlySalary, term.PayDay, term.CreatedById, term.CreatedAtUtc));
    }

    private Task<User?> ReadStaffAsync(int id, CancellationToken token) =>
        db.Users.AsNoTracking().SingleOrDefaultAsync(u => u.Id == id && u.IsActive && u.UserType == UserType.DesktopStaff
            && u.BranchId != null && (actor.HasAllBranchAccess || u.BranchId == actor.BranchId)
            && db.Branches.Any(b => b.Id == u.BranchId && b.IsActive), token);

    private SalaryTerm NewTerm(int employeeId, int branchId, int userId, SalaryTermRequest request) => new()
    {
        EmployeeId = employeeId, BranchId = branchId, EffectiveMonth = request.EffectiveMonth!.Value,
        MonthlySalary = request.MonthlySalary!.Value, PayDay = request.PayDay, CreatedById = userId, CreatedAtUtc = clock.UtcNow,
    };

    private void Record(string action, int employeeId, int branchId, int userId, SalaryTermRequest request) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.Employee, employeeId.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(userId, branchId),
            NewValues = new { request.EffectiveMonth, request.PayDay },
        });

    private static bool ValidTerms(SalaryTermRequest request) =>
        request.EffectiveMonth is { Day: 1 } && request.MonthlySalary is > 0m
        && new CashAmountAttribute().IsValid(request.MonthlySalary) && request.PayDay is >= 1 and <= 31;

    private static Error StaffUnavailable() => Error.NotFound("حساب موظف نشط في هذا الفرع غير موجود.", "employee_user_unavailable");
    private static Error DuplicateEmployee() => Error.Conflict("الحساب مرتبط بموظف بالفعل.", "employee_user_already_linked");
}
