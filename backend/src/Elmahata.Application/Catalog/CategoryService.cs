using System.Globalization;
using Elmahata.Application.Abstractions;
using Elmahata.Application.Activity;
using Elmahata.Application.Common;
using Elmahata.Domain.Catalog;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.Catalog;

/// <summary>
/// Adding, changing and deleting categories, and keeping the paths of the tree.
/// Deactivating a category leaves the categories under it as they are.
/// </summary>
public sealed class CategoryService
{
    private const int MaxDepth = 3;
    private const string RootPath = "/";

    private readonly IAppDbContext _context;
    private readonly IActivityLogger _activity;

    public CategoryService(IAppDbContext context, IActivityLogger activity)
    {
        _context = context;
        _activity = activity;
    }

    public async Task<Result<CategoryDetails>> CreateAsync(
        CreateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        Category? parent = null;

        if (request.ParentId is int parentId)
        {
            parent = await FindAsync(parentId, cancellationToken);

            if (parent is null)
            {
                return Result<CategoryDetails>.Failure(CategoryErrors.ParentNotFound);
            }

            if (DepthOf(parent.Path) >= MaxDepth)
            {
                return Result<CategoryDetails>.Failure(CategoryErrors.TooDeep);
            }
        }

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, request.ParentId, exceptId: null, cancellationToken))
        {
            return Result<CategoryDetails>.Failure(CategoryErrors.NameTaken);
        }

        var category = new Category
        {
            ParentId = request.ParentId,
            Name = name,
            DisplayOrder = request.DisplayOrder,
        };

        // Two saves in one transaction, because the path and the record need the new id.
        await using (var transaction = await _context.Database.BeginTransactionAsync(cancellationToken))
        {
            _context.Categories.Add(category);
            await _context.SaveChangesAsync(cancellationToken);
            category.Path = PathUnder(parent, category.Id);
            Record(
                ActivityActions.CategoryCreated,
                category.Id,
                oldValues: null,
                newValues: CategorySnapshot.Of(category));
            await _context.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        return Result<CategoryDetails>.Success(CategoryDetails.Of(category));
    }

    public async Task<Result<CategoryDetails>> UpdateAsync(
        int id,
        UpdateCategoryRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var category = await FindAsync(id, cancellationToken);

        if (category is null)
        {
            return Result<CategoryDetails>.Failure(CategoryErrors.NotFound);
        }

        var before = CategorySnapshot.Of(category);

        if (request.ParentId != category.ParentId)
        {
            var error = await MoveAsync(category, request.ParentId, cancellationToken);

            if (error is not null)
            {
                return Result<CategoryDetails>.Failure(error);
            }
        }

        var name = request.Name.Trim();

        if (await IsNameTakenAsync(name, request.ParentId, id, cancellationToken))
        {
            return Result<CategoryDetails>.Failure(CategoryErrors.NameTaken);
        }

        category.Name = name;
        category.DisplayOrder = request.DisplayOrder;

        // The request cannot arrive without a value.
        category.IsActive = request.IsActive ?? category.IsActive;

        var after = CategorySnapshot.Of(category);

        if (after != before)
        {
            Record(ActivityActions.CategoryUpdated, id, before, after);
            await _context.SaveChangesAsync(cancellationToken);
        }

        return Result<CategoryDetails>.Success(CategoryDetails.Of(category));
    }

    /// <summary>Deletes a category that has no category and no product under it, active or not.</summary>
    public async Task<Result> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var category = await FindAsync(id, cancellationToken);

        if (category is null)
        {
            return Result.Failure(CategoryErrors.NotFound);
        }

        if (await _context.Categories.AnyAsync(item => item.ParentId == id, cancellationToken))
        {
            return Result.Failure(CategoryErrors.HasChildren);
        }

        if (await _context.Products.AnyAsync(product => product.CategoryId == id, cancellationToken))
        {
            return Result.Failure(CategoryErrors.HasProducts);
        }

        Record(
            ActivityActions.CategoryDeleted,
            id,
            oldValues: CategorySnapshot.Of(category),
            newValues: null);
        _context.Categories.Remove(category);
        await _context.SaveChangesAsync(cancellationToken);

        return Result.Success();
    }

    private static int DepthOf(string path) => path.Count(character => character == '/') - 1;

    private static string PathUnder(Category? parent, int id) =>
        string.Create(CultureInfo.InvariantCulture, $"{parent?.Path ?? RootPath}{id}/");

    // Changes the parent and the paths of the category and of everything under it.
    // Nothing is changed when an error is returned.
    private async Task<Error?> MoveAsync(
        Category category,
        int? parentId,
        CancellationToken cancellationToken)
    {
        Category? parent = null;
        var oldPath = category.Path;

        if (parentId is int wanted)
        {
            parent = await FindAsync(wanted, cancellationToken);

            if (parent is null)
            {
                return CategoryErrors.ParentNotFound;
            }

            if (parent.Path.StartsWith(oldPath, StringComparison.Ordinal))
            {
                return CategoryErrors.Cycle;
            }
        }

        var descendants = await _context.Categories
            .Where(item => item.Path.StartsWith(oldPath) && item.Id != category.Id)
            .ToListAsync(cancellationToken);

        // The levels that move together: the category and the deepest one under it.
        var height = 1 + descendants
            .Select(item => DepthOf(item.Path) - DepthOf(oldPath))
            .DefaultIfEmpty(0)
            .Max();
        var parentDepth = parent is null ? 0 : DepthOf(parent.Path);

        if (parentDepth + height > MaxDepth)
        {
            return CategoryErrors.TooDeep;
        }

        category.ParentId = parentId;
        category.Path = PathUnder(parent, category.Id);

        foreach (var item in descendants)
        {
            item.Path = category.Path + item.Path[oldPath.Length..];
        }

        return null;
    }

    private Task<Category?> FindAsync(int id, CancellationToken cancellationToken) =>
        _context.Categories.SingleOrDefaultAsync(item => item.Id == id, cancellationToken);

    // Names are unique under one parent. The database ignores the letter case.
    private Task<bool> IsNameTakenAsync(
        string name,
        int? parentId,
        int? exceptId,
        CancellationToken cancellationToken) =>
        _context.Categories.AnyAsync(
            item => item.ParentId == parentId && item.Name == name && item.Id != exceptId,
            cancellationToken);

    private void Record(string action, int categoryId, object? oldValues, object? newValues) =>
        _activity.Add(new ActivityEntry(
            action,
            ActivityEntityTypes.Category,
            categoryId.ToString(CultureInfo.InvariantCulture))
        {
            OldValues = oldValues,
            NewValues = newValues,
        });
}
