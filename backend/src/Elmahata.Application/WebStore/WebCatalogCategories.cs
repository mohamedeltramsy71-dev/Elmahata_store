using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.WebStore;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebCatalogCategories(IAppDbContext db)
{
    public async Task<IReadOnlyList<WebCategoryDetails>> ListAsync(int branch, bool publicOnly, CancellationToken token) =>
        await db.WebCategories.AsNoTracking().Where(row => row.BranchId == branch && (!publicOnly || row.IsActive))
            .OrderBy(row => row.SortOrder).ThenBy(row => row.Id)
            .Select(row => new WebCategoryDetails(row.Id, row.ParentId, row.Name, row.Slug, row.SortOrder, row.IsActive))
            .ToListAsync(token);

    public async Task<Result<WebCategoryDetails>> SaveAsync(int branch, long? id, WebCategoryRequest request, CancellationToken token)
    {
        var slug = WebCatalogSlug.Normalize(request.Slug);
        var name = request.Name.Trim();
        if (slug is null || name.Length == 0)
        {
            return Result<WebCategoryDetails>.Failure(Error.Validation("أدخل اسم القسم ومسارًا صالحًا."));
        }

        await using var transaction = await db.BeginConsistentReadAsync(token);
        var categories = await db.WebCategories.Where(row => row.BranchId == branch).ToDictionaryAsync(row => row.Id, token);
        var category = id is long key ? categories.GetValueOrDefault(key) : new WebCategory { BranchId = branch };
        if (category is null)
        {
            return Result<WebCategoryDetails>.Failure(NotFound());
        }

        var visited = new HashSet<long>();
        for (var ancestor = request.ParentId; ancestor is long parent;)
        {
            if (parent == id || !visited.Add(parent) || !categories.TryGetValue(parent, out var node) || !node.IsActive)
            {
                return Result<WebCategoryDetails>.Failure(Error.Validation("اختر قسمًا أعلى صالحًا دون دورة.", "web_category_parent_invalid"));
            }

            ancestor = node.ParentId;
        }

        if (categories.Values.Any(row => row.Id != id && row.Slug == slug))
        {
            return Result<WebCategoryDetails>.Failure(Error.Conflict("مسار القسم مستخدم.", "web_category_slug_used"));
        }

        category.Name = name;
        category.Slug = slug;
        category.ParentId = request.ParentId;
        category.SortOrder = request.SortOrder;
        if (id is null)
        {
            db.WebCategories.Add(category);
        }

        await MarkStoreVersionChangedAsync(branch, token);
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result<WebCategoryDetails>.Success(new(category.Id, category.ParentId, category.Name,
            category.Slug, category.SortOrder, category.IsActive));
    }

    public async Task<Result> SetActiveAsync(int branch, long id, bool active, CancellationToken token)
    {
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var categories = db.WebCategories.Where(row => row.BranchId == branch);
        var category = await categories.SingleOrDefaultAsync(row => row.Id == id, token);
        if (category is null)
        {
            return Result.Failure(NotFound());
        }

        if (active && category.ParentId is long parent && !await categories.AnyAsync(row => row.Id == parent && row.IsActive, token))
        {
            return Result.Failure(Error.Conflict("فعّل القسم الأعلى أولًا.", "web_category_parent_inactive"));
        }

        if (!active && (await categories.AnyAsync(row => row.ParentId == id && row.IsActive, token) ||
            await db.WebListings.AnyAsync(row => row.BranchId == branch && row.CategoryId == id &&
                row.PublishedAtUtc != null && row.HiddenAtUtc == null, token)))
        {
            return Result.Failure(Error.Conflict("أخفِ المنتجات وعطّل الأقسام الفرعية أولًا.", "web_category_in_use"));
        }

        category.IsActive = active;
        await MarkStoreVersionChangedAsync(branch, token);
        await db.SaveChangesAsync(token);
        await transaction.CommitAsync(token);
        return Result.Success();
    }

    private async Task MarkStoreVersionChangedAsync(int branch, CancellationToken token)
    {
        var settings = await db.WebStoreSettings.SingleOrDefaultAsync(row => row.BranchId == branch, token);
        if (settings is not null)
        {
            // Advancing the settings rowversion in this transaction invalidates every API instance.
            db.Entry(settings).Property(row => row.HoldMinutes).IsModified = true;
        }
    }

    private static Error NotFound() => Error.NotFound("قسم المتجر غير موجود.", "web_category_not_found");
}

internal static class WebCatalogSlug
{
    internal static string? Normalize(string value)
    {
        var slug = value.Trim().ToLowerInvariant();
        return slug.Length is > 0 and <= 120 && slug.Split('-').All(part => part.Length > 0 && part.All(char.IsLetterOrDigit))
            ? slug
            : null;
    }
}
