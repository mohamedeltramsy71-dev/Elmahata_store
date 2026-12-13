using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class ExpenseReader(IAppDbContext db, StockBranchResolver branches, ICurrentUser user, PermissionService permissions)
{
    public async Task<Result<ExpenseReport>> ListAsync(ExpenseListQuery query, CancellationToken token)
    {
        var branch = await branches.ResolveAsync(query.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<ExpenseReport>.Failure(branch.Error);
        }

        var from = query.FromUtc?.UtcDateTime;
        var to = query.ToUtcExclusive?.UtcDateTime;
        if (from.HasValue && to.HasValue && from.Value >= to.Value)
        {
            return Result<ExpenseReport>.Failure(Error.Validation("بداية الفترة يجب أن تسبق نهايتها."));
        }

        int branchId = branch.Value;
        var expenses = db.Expenses.AsNoTracking().Where(e => e.BranchId == branchId);
        var access = user.UserId is int id ? await permissions.GetAccessAsync(id, token) : null;
        if (access?.Has("Payroll.View") != true)
        {
            expenses = expenses.Where(e => e.ExpenseKind != ExpenseKind.Salary);
        }

        if (from is DateTime start)
        {
            expenses = expenses.Where(e => e.RecognizedAtUtc >= start);
        }

        if (to is DateTime end)
        {
            expenses = expenses.Where(e => e.RecognizedAtUtc < end);
        }

        if (query.CategoryId is int categoryId)
        {
            expenses = expenses.Where(e => e.CategoryId == categoryId);
        }

        if (query.Kind is ExpenseKind kind)
        {
            expenses = expenses.Where(e => e.ExpenseKind == kind);
        }

        await using var snapshot = await db.BeginConsistentReadAsync(token);
        var totals = await (from expense in expenses
                            join category in db.ExpenseCategories.AsNoTracking()
                                on new { expense.BranchId, expense.CategoryId } equals new { category.BranchId, CategoryId = category.Id }
                            group expense by new { expense.CategoryId, category.Name } into grouped
                            orderby grouped.Key.Name, grouped.Key.CategoryId
                            select new ExpenseCategoryTotal(grouped.Key.CategoryId, grouped.Key.Name,
                                grouped.Count(), grouped.Sum(e => e.SignedAmount))).ToListAsync(token);

        var pageQuery = expenses.OrderByDescending(e => e.RecognizedAtUtc).ThenByDescending(e => e.Id)
            .Skip((query.Page - 1) * query.PageSize).Take(query.PageSize);
        var rows = await (from expense in pageQuery
                          let number = db.MoneyTransactions.Where(t => t.BranchId == branchId && t.Id == expense.MoneyTransactionId)
                              .Select(t => t.Number).FirstOrDefault()
                              ?? db.PayrollRuns.Where(r => r.BranchId == branchId && r.Id == expense.PayrollRunId)
                                  .Select(r => r.Number).FirstOrDefault()
                          orderby expense.RecognizedAtUtc descending, expense.Id descending
                          select new ExpenseHistoryRow(expense.Id, expense.CategoryId, expense.CategoryNameSnapshot,
                              expense.ExpenseKind, expense.SignedAmount, expense.RecognizedAtUtc, expense.CreatedById,
                              expense.MoneyTransactionId, expense.PayrollRunId, expense.ReversalOfExpenseId, number,
                              db.MoneyEntries.Where(e => e.BranchId == branchId && e.TransactionId == expense.MoneyTransactionId
                                  && (expense.ExpenseKind == ExpenseKind.Direct || e.Role == EntryRole.Fee || e.Role == EntryRole.FeeRefund))
                                  .OrderBy(e => e.LineNo).Select(e => (long?)e.AccountId).FirstOrDefault(),
                              db.MoneyEntries.Where(e => e.BranchId == branchId && e.TransactionId == expense.MoneyTransactionId
                                  && (expense.ExpenseKind == ExpenseKind.Direct || e.Role == EntryRole.Fee || e.Role == EntryRole.FeeRefund))
                                  .OrderBy(e => e.LineNo).Select(e => e.ShiftId).FirstOrDefault(),
                              expense.Notes)).ToListAsync(token);
        await snapshot.CommitAsync(token);

        return Result<ExpenseReport>.Success(new(branchId, from, to, totals.Sum(c => c.NetAmount), totals,
            new PagedResult<ExpenseHistoryRow>(rows, query.Page, query.PageSize, totals.Sum(c => c.Count))));
    }
}
