using Elmahata.Application.Abstractions;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record WebCategoryVersion(int BranchId, byte[] RowVersion);

public sealed class WebCatalogScope(IAppDbContext db, ICurrentUser currentUser, WebStoreConfiguration settings, WebBranchScope scope)
{
    public async Task<Result<int>> PublicAsync(CancellationToken token)
    {
        var store = await settings.ActiveAsync(token);
        return store is null ? Unavailable<int>() : Bind(store.BranchId);
    }

    public async Task<Result<WebCategoryVersion>> PublicCategoryVersionAsync(CancellationToken token)
    {
        var version = await settings.ActiveCategoryVersionAsync(token);
        if (version is null) return Unavailable<WebCategoryVersion>();
        scope.Bind(version.BranchId);
        return Result<WebCategoryVersion>.Success(version);
    }

    public async Task<Result<int>> AdminAsync(int? requested, CancellationToken token)
    {
        var user = await db.Users.AsNoTracking().Where(row => row.Id == currentUser.UserId && row.IsActive)
            .Select(row => new { row.UserType, row.BranchId }).SingleOrDefaultAsync(token);
        if (user is null || user.UserType is not (UserType.Owner or UserType.WebStaff))
        {
            return Forbidden();
        }

        if (user.UserType == UserType.Owner && requested is int branch)
        {
            return await db.Branches.AnyAsync(row => row.Id == branch && row.IsActive, token) ? Bind(branch) : Unavailable<int>();
        }

        var store = await settings.ActiveAsync(token);
        if (store is null)
        {
            return Unavailable<int>();
        }

        if ((user.BranchId is int assigned && assigned != store.BranchId) ||
            (requested is int other && other != store.BranchId))
        {
            return Forbidden();
        }

        return Bind(store.BranchId);
    }

    private Result<int> Bind(int branch)
    {
        scope.Bind(branch);
        return Result<int>.Success(branch);
    }

    private static Result<int> Forbidden() => Result<int>.Failure(
        Error.Forbidden("الفرع خارج نطاق موظف المتجر.", "web_admin_branch_forbidden"));

    private static Result<T> Unavailable<T>() where T : notnull => Result<T>.Failure(
        Error.NotFound("لا يوجد فرع متجر متاح.", "web_catalog_branch_unavailable"));
}
