using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Numbering;
using Elmahata.Application.Time;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Numbering;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class PayrollService(IAppDbContext db, IFinanceRowLocks locks, ICurrentUser actor, IClock clock,
    IDocumentNumberService numbers, IActivityLogger activity)
{
    private static readonly Error EmployeeMissing = Error.NotFound("الموظف غير موجود.", "employee_not_found");
    private static readonly Error PeriodInvalid = Error.Validation("اختر الموظف وأول يوم من شهر المرتب.");

    public async Task<Result<PayrollPreviewDetails>> PreviewAsync(PayrollMonthRequest request, CancellationToken token)
    {
        if (request.EmployeeId <= 0 || request.SalaryMonth is not { Day: 1 } month)
        {
            return Result<PayrollPreviewDetails>.Failure(PeriodInvalid);
        }

        await using var snapshot = await db.BeginConsistentReadAsync(token);
        if (!await db.Employees.AnyAsync(e => e.Id == request.EmployeeId && e.IsActive, token))
        {
            return Result<PayrollPreviewDetails>.Failure(EmployeeMissing);
        }

        var result = await CalculateAsync(request.EmployeeId, month, clock.UtcNow, token);
        await snapshot.CommitAsync(token);
        if (result.IsFailure)
        {
            return Result<PayrollPreviewDetails>.Failure(result.Error);
        }

        var draft = result.Value;
        var salary = draft.Salary;
        var visible = salary.Allocations.Where(a => draft.VisibleAdvanceIds.Contains(a.AdvanceId)).ToArray();
        return Result<PayrollPreviewDetails>.Success(new(request.EmployeeId, draft.Term.BranchId, month, draft.DueDate,
            salary.Gross, salary.Deducted, salary.NetPayable, visible.Sum(a => a.Remaining), visible));
    }

    public async Task<Result<PayrollDetails>> FindAsync(long id, CancellationToken token)
    {
        var run = await db.PayrollRuns.AsNoTracking().SingleOrDefaultAsync(r => r.Id == id, token);
        if (run is null)
        {
            return Result<PayrollDetails>.Failure(Error.NotFound("استحقاق المرتب غير موجود.", "payroll_not_found"));
        }

        var deductions = await (from deduction in db.AdvanceDeductions.AsNoTracking()
                                join advance in db.EmployeeAdvances.AsNoTracking() on deduction.AdvanceId equals advance.Id
                                where deduction.PayrollRunId == run.Id
                                orderby advance.PaidAtUtc, advance.Id
                                select new PayrollDeductionDetails(deduction.AdvanceId, deduction.Amount)).ToListAsync(token);
        var visiblePayments = db.PayrollPayments.Where(p => p.BranchId == run.BranchId && p.PayrollRunId == run.Id);
        var payments = await PayrollPaymentHistory.Query(db, visiblePayments).ToListAsync(token);
        var paid = PayrollPaymentHistory.PaidAmount(payments);
        return Result<PayrollDetails>.Success(new(run.Id, run.BranchId, run.EmployeeId, run.EmployeeNameSnapshot,
            run.SalaryMonth, run.DueDate, run.GrossSalary, run.AdvanceDeducted, run.NetPayable, run.Number,
            run.ApprovedAtUtc, run.ApprovedById, deductions, paid, run.NetPayable - paid, payments));
    }

    public async Task<Result<PayrollApprovalReceipt>> ApproveAsync(PayrollMonthRequest request, CancellationToken token)
    {
        if (request.EmployeeId <= 0 || request.SalaryMonth is not { Day: 1 } month)
        {
            return Result<PayrollApprovalReceipt>.Failure(PeriodInvalid);
        }

        if (!await db.Employees.AnyAsync(e => e.Id == request.EmployeeId && e.IsActive, token))
        {
            return Result<PayrollApprovalReceipt>.Failure(EmployeeMissing);
        }

        var employee = await locks.EmployeeAsync(request.EmployeeId, token);
        if (!employee.IsActive)
        {
            return Result<PayrollApprovalReceipt>.Failure(EmployeeMissing);
        }

        var now = clock.UtcNow;
        var result = await CalculateAsync(employee.Id, month, now, token);
        if (result.IsFailure)
        {
            return Result<PayrollApprovalReceipt>.Failure(result.Error);
        }

        var draft = result.Value;
        int branchId = draft.Term.BranchId;
        var category = await db.ExpenseCategories.AsNoTracking().SingleOrDefaultAsync(c =>
            c.BranchId == branchId && c.SystemKind == ExpenseKind.Salary && c.IsActive, token);
        if (category is null)
        {
            return Result<PayrollApprovalReceipt>.Failure(Error.Conflict("تصنيف المرتبات غير متاح لهذا الفرع.", "payroll_category_unavailable"));
        }

        int approvedBy = actor.UserId ?? throw new InvalidOperationException("Payroll approval requires a signed-in actor.");
        string employeeName = await db.Users.Where(u => u.Id == employee.UserId).Select(u => u.FullName).SingleAsync(token);
        var number = await numbers.NextAsync(branchId, DocumentType.PayrollRun, token);
        var run = new PayrollRun
        {
            BranchId = branchId, EmployeeId = employee.Id, SalaryTermId = draft.Term.Id, SalaryMonth = month,
            DueDate = draft.DueDate, EmployeeNameSnapshot = employeeName, GrossSalary = draft.Salary.Gross,
            AdvanceDeducted = draft.Salary.Deducted, NetPayable = draft.Salary.NetPayable,
            Number = number.Text, ApprovedAtUtc = now, ApprovedById = approvedBy,
        };
        db.PayrollRuns.Add(run);
        await db.SaveChangesAsync(token);

        db.AdvanceDeductions.AddRange(draft.Salary.Allocations.Where(a => a.Deducted > 0m).Select(a => new AdvanceDeduction
        {
            BranchId = branchId, PayrollRunId = run.Id, EmployeeId = employee.Id, AdvanceId = a.AdvanceId, Amount = a.Deducted,
        }));
        db.Expenses.Add(new Expense
        {
            BranchId = branchId, CategoryId = category.Id, CategoryNameSnapshot = category.Name, ExpenseKind = ExpenseKind.Salary,
            SignedAmount = run.GrossSalary, CreatedById = approvedBy, RecognizedAtUtc = now, PayrollRunId = run.Id,
        });
        activity.Add(new ActivityEntry(ActivityActions.PayrollApproved, ActivityEntityTypes.PayrollRun,
            run.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(approvedBy, branchId),
            NewValues = new { run.Number, run.EmployeeId, run.SalaryMonth, run.DueDate },
        });
        await db.SaveChangesAsync(token);
        return Result<PayrollApprovalReceipt>.Success(new(run.Id, run.Number));
    }

    private async Task<Result<PayrollDraft>> CalculateAsync(int employeeId, DateOnly month, DateTime now, CancellationToken token)
    {
        // Salary terms and month uniqueness follow the employee across branches. Check scope before returning payroll data.
        var terms = db.SalaryTerms.IgnoreQueryFilters().AsNoTracking().Where(t => t.EmployeeId == employeeId && t.EffectiveMonth <= month);
        var term = await terms.OrderByDescending(t => t.EffectiveMonth).FirstOrDefaultAsync(token);
        if (term is null || (!actor.HasAllBranchAccess && actor.BranchId != term.BranchId))
        {
            return Result<PayrollDraft>.Failure(Error.NotFound("شروط المرتب لهذا الشهر غير متاحة.", "payroll_term_unavailable"));
        }

        var calendar = new BusinessCalendar(clock, dayStartHour: 0);
        var dueDate = PayrollRules.DueDate(month, term.PayDay);
        if (dueDate > calendar.GetBusinessDate(now))
        {
            return Result<PayrollDraft>.Failure(Error.Conflict("تاريخ استحقاق المرتب لم يحن بعد.", "payroll_not_due"));
        }

        var firstMonth = await terms.OrderBy(t => t.EffectiveMonth).Select(t => t.EffectiveMonth).FirstAsync(token);
        var approved = (await db.PayrollRuns.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.EmployeeId == employeeId && r.SalaryMonth <= month)
            .Select(r => r.SalaryMonth).ToListAsync(token)).ToHashSet();
        if (approved.Contains(month))
        {
            return Result<PayrollDraft>.Failure(Error.Conflict("مرتب هذا الشهر معتمد بالفعل.", "payroll_already_approved"));
        }

        for (var prior = firstMonth; prior < month; prior = prior.AddMonths(1))
        {
            if (!approved.Contains(prior))
            {
                return Result<PayrollDraft>.Failure(Error.Conflict("يجب اعتماد أقدم شهر مستحق أولاً.", "payroll_prior_month_pending"));
            }
        }

        var cutoff = calendar.GetDayRange(dueDate).EndUtc;
        var advances = await (from advance in db.EmployeeAdvances.IgnoreQueryFilters().AsNoTracking()
                              where advance.EmployeeId == employeeId && advance.PaidAtUtc < cutoff && advance.PaidAtUtc <= now
                                  && !db.MoneyTransactions.IgnoreQueryFilters().Any(t => t.BranchId == advance.BranchId
                                      && t.ReversalOfId == advance.MoneyTransactionId)
                              let deducted = db.AdvanceDeductions.IgnoreQueryFilters().Where(d => d.AdvanceId == advance.Id)
                                  .Sum(d => (decimal?)d.Amount) ?? 0m
                              select new { advance.Id, advance.BranchId, advance.PaidAtUtc, Outstanding = advance.Amount - deducted })
            .ToListAsync(token);
        var salary = PayrollRules.Allocate(employeeId, term.MonthlySalary, cutoff,
            advances.Select(a => new OutstandingAdvance(a.Id, employeeId, DateTime.SpecifyKind(a.PaidAtUtc, DateTimeKind.Utc), a.Outstanding)));
        var visible = advances.Where(a => actor.HasAllBranchAccess || a.BranchId == term.BranchId).Select(a => a.Id).ToHashSet();
        if (salary.Allocations.Any(a => a.Deducted > 0m && !visible.Contains(a.AdvanceId)))
        {
            return Result<PayrollDraft>.Failure(Error.Forbidden("مراجعة واعتماد هذا المرتب يتطلبان صلاحية تشمل الفروع المعنية."));
        }

        return Result<PayrollDraft>.Success(new(term, dueDate, salary, visible));
    }

    private sealed record PayrollDraft(SalaryTerm Term, DateOnly DueDate, SalaryPreview Salary, HashSet<long> VisibleAdvanceIds);
}
