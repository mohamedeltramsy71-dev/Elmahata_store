using Elmahata.Application.Common;
using Elmahata.Domain.Finance;

namespace Elmahata.Application.Finance;

internal static class FinancePostingResult
{
    internal static async Task<Result<MoneyTransaction>> ExecuteAsync(Func<Task<Result<MoneyTransaction>>> post)
    {
        try
        {
            return await post();
        }
        catch (UnauthorizedAccessException)
        {
            return Result<MoneyTransaction>.Failure(Error.Forbidden("لا تملك صلاحية الصرف من هذا الحساب أو الوردية."));
        }
        catch (ArgumentException e) when (e.ParamName == "value"
            || e.Message is "Invalid account or shift." or "Invalid drawer or wallet details.")
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("راجع الحساب والوردية.", "finance_invalid_movement"));
        }
        catch (InvalidOperationException e) when (e.Message == "Insufficient funds.")
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("الرصيد غير كافٍ.", "finance_insufficient_funds"));
        }
        catch (InvalidOperationException e) when (e.Message is "An open shift in the same branch is required."
            or "Finance is not active for this branch." or "Account unavailable." or "Wallet method unavailable."
            or "Posting predates activation." or "Account chronology or ledger balance mismatch.")
        {
            return Result<MoneyTransaction>.Failure(Error.Conflict("الحساب أو الوردية غير متاحين للعملية.", "finance_movement_unavailable"));
        }
    }
}
