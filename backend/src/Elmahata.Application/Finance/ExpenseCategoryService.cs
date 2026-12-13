using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Application.Stock;
using Elmahata.Domain.Finance;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Finance;

public sealed class ExpenseCategoryService(IAppDbContext db, StockBranchResolver branches, IFinanceRowLocks locks,
    ICurrentUser actor, IActivityLogger activity, ISaveConflictDetector conflicts)
{
    private static readonly Error Missing = Error.NotFound("تصنيف المصروف غير موجود.", "expense_category_not_found");
    private static readonly Error Duplicate = Error.Conflict("اسم التصنيف مستخدم في هذا الفرع.", "expense_category_name_taken");
    private static readonly Error InvalidName = Error.Validation("اسم التصنيف مطلوب ويجب ألا يتجاوز 160 حرفًا.");

    public async Task<Result<IReadOnlyList<ExpenseCategoryDetails>>> ListAsync(int? branchId, bool includeInactive,
        CancellationToken token)
    {
        var branch = await branches.ResolveAsync(branchId, token);
        if (branch.IsFailure)
        {
            return Result<IReadOnlyList<ExpenseCategoryDetails>>.Failure(branch.Error);
        }

        var categories = await db.ExpenseCategories.AsNoTracking()
            .Where(c => c.BranchId == branch.Value && (includeInactive || c.IsActive))
            .OrderBy(c => c.Name).ThenBy(c => c.Id)
            .Select(c => new ExpenseCategoryDetails(c.Id, c.BranchId, c.Name, c.SystemKind, c.IsActive))
            .ToListAsync(token);
        return Result<IReadOnlyList<ExpenseCategoryDetails>>.Success(categories);
    }

    public async Task<Result<ExpenseCategoryDetails>> CreateAsync(CreateExpenseCategoryRequest request, CancellationToken token)
    {
        string name = request.Name.Trim();
        string normalized = name.ToUpperInvariant();
        if (name.Length is 0 or > 160 || normalized.Length > 160)
        {
            return Result<ExpenseCategoryDetails>.Failure(InvalidName);
        }

        var branch = await branches.ResolveAsync(request.BranchId, token);
        if (branch.IsFailure)
        {
            return Result<ExpenseCategoryDetails>.Failure(branch.Error);
        }

        if (!await db.Branches.AnyAsync(b => b.Id == branch.Value && b.IsActive, token))
        {
            return Result<ExpenseCategoryDetails>.Failure(Error.Conflict("الفرع غير نشط.", "expense_branch_inactive"));
        }

        if (await NameTakenAsync(branch.Value, normalized, exceptId: null, token))
        {
            return Result<ExpenseCategoryDetails>.Failure(Duplicate);
        }

        // The API's idempotency transaction includes both saves.
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Expense category creation requires a transaction.");
        }

        var category = new ExpenseCategory { BranchId = branch.Value, Name = name, NormalizedName = normalized };
        db.ExpenseCategories.Add(category);
        if (!await SaveCategoryAsync(token))
        {
            return Result<ExpenseCategoryDetails>.Failure(Duplicate);
        }

        Record(ActivityActions.ExpenseCategoryCreated, category, null);
        await db.SaveChangesAsync(token);
        return Result<ExpenseCategoryDetails>.Success(Details(category));
    }

    public async Task<Result<ExpenseCategoryDetails>> UpdateAsync(int id, UpdateExpenseCategoryRequest request, CancellationToken token)
    {
        string name = request.Name.Trim();
        string normalized = name.ToUpperInvariant();
        if (name.Length is 0 or > 160 || normalized.Length > 160)
        {
            return Result<ExpenseCategoryDetails>.Failure(InvalidName);
        }

        int? branchId = await db.ExpenseCategories.AsNoTracking().Where(c => c.Id == id)
            .Select(c => (int?)c.BranchId).SingleOrDefaultAsync(token);
        if (branchId is not int branch)
        {
            return Result<ExpenseCategoryDetails>.Failure(Missing);
        }

        await using var transaction = await db.Database.BeginTransactionAsync(token);
        await locks.ExpenseCategoryAsync(branch, id, token);
        var category = await db.ExpenseCategories.SingleOrDefaultAsync(c => c.Id == id && c.BranchId == branch, token);
        if (category is null)
        {
            return Result<ExpenseCategoryDetails>.Failure(Missing);
        }

        bool active = request.IsActive ?? category.IsActive;
        if (category.Name == name && category.IsActive == active)
        {
            return Result<ExpenseCategoryDetails>.Success(Details(category));
        }

        if (category.SystemKind.HasValue)
        {
            return Result<ExpenseCategoryDetails>.Failure(Error.Conflict("تصنيفات الرسوم والمرتبات يديرها النظام.", "expense_category_system"));
        }

        if (await NameTakenAsync(branch, normalized, id, token))
        {
            return Result<ExpenseCategoryDetails>.Failure(Duplicate);
        }

        var before = new { category.Name, category.IsActive };
        category.Name = name;
        category.NormalizedName = normalized;
        category.IsActive = active;
        Record(ActivityActions.ExpenseCategoryUpdated, category, before);
        if (!await SaveCategoryAsync(token))
        {
            return Result<ExpenseCategoryDetails>.Failure(Duplicate);
        }

        await transaction.CommitAsync(token);
        return Result<ExpenseCategoryDetails>.Success(Details(category));
    }

    private Task<bool> NameTakenAsync(int branchId, string normalized, int? exceptId, CancellationToken token) =>
        db.ExpenseCategories.AnyAsync(c => c.BranchId == branchId && c.NormalizedName == normalized && c.Id != exceptId, token);

    private async Task<bool> SaveCategoryAsync(CancellationToken token)
    {
        try
        {
            await db.SaveChangesAsync(token);
            return true;
        }
        catch (DbUpdateException e) when (conflicts.Detect(e) == SaveConflict.DuplicateValue)
        {
            return false;
        }
    }

    private void Record(string action, ExpenseCategory category, object? before) =>
        activity.Add(new ActivityEntry(action, ActivityEntityTypes.ExpenseCategory, category.Id.ToString(CultureInfo.InvariantCulture))
        {
            Actor = new ActivityActor(actor.UserId, category.BranchId),
            OldValues = before,
            NewValues = new { category.Name, category.IsActive },
        });

    private static ExpenseCategoryDetails Details(ExpenseCategory category) =>
        new(category.Id, category.BranchId, category.Name, category.SystemKind, category.IsActive);
}
