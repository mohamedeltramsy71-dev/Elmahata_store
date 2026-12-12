using Elmahata.Domain.Branches;
using Elmahata.Domain.Finance;

namespace Elmahata.Application.Finance;

public static class DefaultExpenseCategories
{
    public static IEnumerable<ExpenseCategory> Create(Branch branch)
    {
        yield return NewCategory(branch, ExpenseKind.TransferFee, "رسوم التحويل");
        yield return NewCategory(branch, ExpenseKind.Salary, "المرتبات");
    }

    private static ExpenseCategory NewCategory(Branch branch, ExpenseKind kind, string name) =>
        new() { Branch = branch, BranchId = branch.Id, SystemKind = kind, Name = name, NormalizedName = name };
}
