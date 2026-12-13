using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class ExpenseService(IAppDbContext db, MoneyPostingService posting)
{
    public async Task<Result<PostedExpense>> CreateAsync(CreateExpenseRequest request, CancellationToken token)
    {
        string reason = request.Reason.Trim();
        if (request.CategoryId <= 0 || request.AccountId <= 0 || request.Amount is not > 0m
            || !new CashAmountAttribute().IsValid(request.Amount) || reason.Length is 0 or > 300)
        {
            return Result<PostedExpense>.Failure(Error.Validation("سجّل الحساب والتصنيف ومبلغًا موجبًا وسبب المصروف."));
        }

        var account = await db.MoneyAccounts.AsNoTracking().SingleOrDefaultAsync(a => a.Id == request.AccountId, token);
        if (account is null)
        {
            return Result<PostedExpense>.Failure(Error.NotFound("الحساب المالي غير موجود.", "finance_account_not_found"));
        }

        return await PostAsync(() => posting.PostExpenseAsync(account.BranchId, new(account.Id, request.ShiftId),
            request.CategoryId, request.Amount.Value, reason, token), token);
    }

    public Task<Result<PostedExpense>> ReverseAsync(long id, ReverseExpenseRequest request, CancellationToken token)
    {
        string reason = request.Reason.Trim();
        return reason.Length is 0 or > 300
            ? Task.FromResult(Result<PostedExpense>.Failure(Error.Validation("سجّل سبب عكس المصروف.")))
            : PostAsync(() => posting.ReverseExpenseAsync(id, request.ShiftId, reason, token), token);
    }

    private async Task<Result<PostedExpense>> PostAsync(Func<Task<Result<MoneyTransaction>>> post, CancellationToken token)
    {
        Result<MoneyTransaction> result;
        try
        {
            result = await post();
        }
        catch (UnauthorizedAccessException)
        {
            return Result<PostedExpense>.Failure(Error.Forbidden("لا تملك صلاحية الصرف من هذا الحساب أو الدرج."));
        }
        catch (ArgumentException e) when (e.ParamName == "value"
            || e.Message is "Invalid account or shift." or "Invalid drawer or wallet details.")
        {
            return Result<PostedExpense>.Failure(Error.Conflict("راجع حدود الرصيد والوردية المحددة.", "finance_invalid_movement"));
        }
        catch (InvalidOperationException e) when (e.Message == "Insufficient funds.")
        {
            return Result<PostedExpense>.Failure(Error.Conflict("الرصيد المتاح لا يكفي.", "finance_insufficient_funds"));
        }
        catch (InvalidOperationException e) when (e.Message is "An open shift in the same branch is required."
            or "Finance is not active for this branch." or "Account unavailable." or "Wallet method unavailable."
            or "Posting predates activation." or "Account chronology or ledger balance mismatch.")
        {
            return Result<PostedExpense>.Failure(Error.Conflict(
                "الحساب أو الوردية غير متاحين للترحيل.", "finance_movement_unavailable"));
        }

        if (result.IsFailure)
        {
            return Result<PostedExpense>.Failure(result.Error);
        }

        var header = result.Value;
        var expense = await db.Expenses.AsNoTracking()
            .SingleAsync(e => e.BranchId == header.BranchId && e.MoneyTransactionId == header.Id, token);
        var entry = await db.MoneyEntries.AsNoTracking()
            .SingleAsync(e => e.BranchId == header.BranchId && e.TransactionId == header.Id, token);
        return Result<PostedExpense>.Success(new(expense.Id, expense.BranchId, expense.CategoryId,
            expense.CategoryNameSnapshot, expense.ExpenseKind, header.Id, header.Number, entry.AccountId, entry.ShiftId,
            expense.SignedAmount, entry.BalanceAfter, expense.RecognizedAtUtc, expense.CreatedById, expense.Notes,
            expense.ReversalOfExpenseId));
    }
}
