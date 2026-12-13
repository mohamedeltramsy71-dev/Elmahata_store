using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class EmployeeAdvanceService(IAppDbContext db, ICurrentUser actor, IUserLock users, MoneyPostingService posting)
{
    private static readonly Error EmployeeMissing = Error.NotFound("الموظف غير موجود.", "employee_not_found");
    private static readonly Error InvalidRequest = Error.Validation("راجع مبلغ السلفة والحساب والوردية والسبب.");

    public async Task<Result<IReadOnlyList<EmployeeAdvanceDetails>>> ListAsync(int employeeId, CancellationToken token)
    {
        if (!await db.Employees.AnyAsync(e => e.Id == employeeId, token))
        {
            return Result<IReadOnlyList<EmployeeAdvanceDetails>>.Failure(EmployeeMissing);
        }

        var advances = await (from advance in db.EmployeeAdvances.AsNoTracking()
                              where advance.EmployeeId == employeeId
                                  && (actor.HasAllBranchAccess || advance.BranchId == actor.BranchId)
                              let reversalId = db.MoneyTransactions.Where(t => t.BranchId == advance.BranchId
                                      && t.ReversalOfId == advance.MoneyTransactionId).Select(t => (long?)t.Id).FirstOrDefault()
                              // Only the scoped advance is exposed. Its deductions may span branches.
                              let deducted = db.AdvanceDeductions.IgnoreQueryFilters()
                                  .Where(d => d.AdvanceId == advance.Id).Sum(d => (decimal?)d.Amount) ?? 0m
                              orderby advance.PaidAtUtc descending, advance.Id descending
                              select new EmployeeAdvanceDetails(advance.Id, advance.EmployeeId, advance.BranchId,
                                  advance.Amount, reversalId.HasValue ? 0m : advance.Amount - deducted, advance.PaidAtUtc,
                                  advance.MoneyTransactionId, reversalId, advance.ApprovedById, advance.Reason))
            .ToListAsync(token);
        return Result<IReadOnlyList<EmployeeAdvanceDetails>>.Success(advances);
    }

    public async Task<Result<EmployeeAdvanceDetails>> CreateAsync(int employeeId, CreateEmployeeAdvanceRequest request,
        CancellationToken token)
    {
        string reason = request.Reason.Trim();
        if (request.AccountId <= 0 || request.ShiftId is <= 0 || request.Amount is not > 0m
            || !new CashAmountAttribute().IsValid(request.Amount) || reason.Length is 0 or > 300)
        {
            return Result<EmployeeAdvanceDetails>.Failure(InvalidRequest);
        }

        var employee = await db.Employees.AsNoTracking().SingleOrDefaultAsync(e => e.Id == employeeId, token);
        if (employee is null)
        {
            return Result<EmployeeAdvanceDetails>.Failure(EmployeeMissing);
        }

        var account = await db.MoneyAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AccountId, token);
        if (account is null)
        {
            return Result<EmployeeAdvanceDetails>.Failure(Error.NotFound("الحساب المالي غير موجود.", "finance_account_not_found"));
        }

        await users.AcquireAsync(employee.UserId, token);
        if (!await db.Users.AnyAsync(u => u.Id == employee.UserId && u.IsActive && u.UserType == UserType.DesktopStaff
                && u.BranchId == account.BranchId, token)
            || !await db.SalaryTerms.AnyAsync(t => t.EmployeeId == employeeId && t.BranchId == account.BranchId, token))
        {
            return Result<EmployeeAdvanceDetails>.Failure(Error.Conflict(
                "اختر حساباً في فرع الموظف النشط الذي سُجّلت فيه شروط مرتبه.", "advance_employee_branch_unavailable"));
        }

        var result = await FinancePostingResult.ExecuteAsync(() => posting.PostAdvanceAsync(account.BranchId, employeeId,
            new(account.Id, request.ShiftId), request.Amount.Value, reason, token));
        if (result.IsFailure)
        {
            return Result<EmployeeAdvanceDetails>.Failure(result.Error);
        }

        var header = result.Value;
        var advance = new EmployeeAdvance
        {
            BranchId = header.BranchId, EmployeeId = employeeId, Amount = request.Amount.Value,
            PaidAtUtc = header.OccurredAtUtc, MoneyTransactionId = header.Id, ApprovedById = header.ActorId, Reason = reason,
        };
        db.EmployeeAdvances.Add(advance);
        await db.SaveChangesAsync(token);
        return Result<EmployeeAdvanceDetails>.Success(new(advance.Id, employeeId, advance.BranchId, advance.Amount,
            advance.Amount, advance.PaidAtUtc, header.Id, null, advance.ApprovedById, advance.Reason));
    }

    public async Task<Result<AdvanceReversalReceipt>> ReverseAsync(int employeeId, long id, ReverseEmployeeAdvanceRequest request,
        CancellationToken token)
    {
        string reason = request.Reason.Trim();
        if (request.ShiftId is <= 0 || reason.Length is 0 or > 300)
        {
            return Result<AdvanceReversalReceipt>.Failure(InvalidRequest);
        }

        var advance = await db.EmployeeAdvances.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id && a.EmployeeId == employeeId, token);
        if (advance is null)
        {
            return Result<AdvanceReversalReceipt>.Failure(Error.NotFound("السلفة غير موجودة.", "advance_not_found"));
        }

        var result = await FinancePostingResult.ExecuteAsync(() => posting.ReverseAdvanceAsync(advance, request.ShiftId, reason, token));
        return result.IsSuccess
            ? Result<AdvanceReversalReceipt>.Success(new(id, result.Value.Id, result.Value.Number, result.Value.OccurredAtUtc))
            : Result<AdvanceReversalReceipt>.Failure(result.Error);
    }
}
