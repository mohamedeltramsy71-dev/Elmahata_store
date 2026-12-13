using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class EmployeeStatementService(IAppDbContext db, EmployeeService employees, EmployeeAdvanceService advances)
{
    public async Task<Result<EmployeeStatement>> GetAsync(int employeeId, CancellationToken token)
    {
        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var salaryTerms = await employees.TermsAsync(employeeId, token);
        if (salaryTerms.IsFailure)
        {
            return Result<EmployeeStatement>.Failure(salaryTerms.Error);
        }

        var advanceList = await advances.ListAsync(employeeId, token);
        if (advanceList.IsFailure)
        {
            return Result<EmployeeStatement>.Failure(advanceList.Error);
        }

        var runs = db.PayrollRuns.AsNoTracking().Where(r => r.EmployeeId == employeeId);
        var months = await runs.OrderByDescending(r => r.SalaryMonth).ToListAsync(token);
        var visiblePayments = db.PayrollPayments.Where(p => runs.Any(r => r.Id == p.PayrollRunId && r.BranchId == p.BranchId));
        var payments = await PayrollPaymentHistory.Query(db, visiblePayments).ToListAsync(token);
        await snapshot.CommitAsync(token);

        var byRun = payments.ToLookup(p => p.PayrollRunId);
        var history = months.Select(r =>
        {
            var items = byRun[r.Id].ToArray();
            var paid = PayrollPaymentHistory.PaidAmount(items);
            return new EmployeePayrollMonth(r.Id, r.BranchId, r.Number, r.SalaryMonth, r.DueDate, r.GrossSalary,
                r.AdvanceDeducted, r.NetPayable, paid, r.NetPayable - paid, items);
        }).ToArray();
        return Result<EmployeeStatement>.Success(new(employeeId, history.Sum(m => m.RemainingPayable),
            advanceList.Value.Sum(a => a.Outstanding), salaryTerms.Value, advanceList.Value, history));
    }
}
