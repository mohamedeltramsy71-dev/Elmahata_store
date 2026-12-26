using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed record WebDashboardBranch(int Id, string Name);
public sealed record WebDashboardDetails(int? BranchId, bool StoreEnabled, int? HoldMinutes,
    IReadOnlyList<WebDashboardBranch> Branches, IReadOnlyList<string> Permissions, WebDashboardSummary? Summary = null);

public sealed class WebDashboard(IAppDbContext db, ICurrentUser currentUser, PermissionService permissions,
    WebBranchScope scope, WebReportReader reports, IClock clock)
{
    public async Task<Result<WebDashboardDetails>> GetAsync(int? requestedBranchId, CancellationToken token)
    {
        if (currentUser.UserId is not int userId)
        {
            return Result<WebDashboardDetails>.Failure(Error.Unauthorized("سجّل الدخول بلوحة المتجر."));
        }

        var user = await db.Users.AsNoTracking().Where(row => row.Id == userId && row.IsActive)
            .Select(row => new { row.UserType, row.BranchId }).SingleOrDefaultAsync(token);
        var access = await permissions.GetAccessAsync(userId, token);
        if (user is null || user.UserType is not (UserType.Owner or UserType.WebStaff) ||
            access is not { IsActive: true, MustChangePassword: false } || !access.Has("WebDashboard.View"))
        {
            return Result<WebDashboardDetails>.Failure(Error.Forbidden("غير مصرح بعرض لوحة المتجر."));
        }

        var isOwner = user.UserType == UserType.Owner;
        await using var transaction = await db.BeginConsistentReadAsync(token);
        var available = db.Branches.AsNoTracking().Where(row => row.IsActive);
        var enabledBranchId = await db.WebStoreSettings.AsNoTracking()
            .Where(settings => settings.Enabled && available.Any(branch => branch.Id == settings.BranchId))
            .Select(settings => (int?)settings.BranchId).SingleOrDefaultAsync(token);
        var branchId = requestedBranchId ?? enabledBranchId;

        if (!isOwner)
        {
            if ((user.BranchId is int assigned && assigned != branchId) || branchId != enabledBranchId)
            {
                return Result<WebDashboardDetails>.Failure(Error.Forbidden("الفرع خارج نطاق موظف المتجر.", "web_admin_branch_forbidden"));
            }

            if (enabledBranchId is null)
            {
                return Result<WebDashboardDetails>.Failure(Error.NotFound("لا يوجد فرع متجر نشط.", "web_store_unavailable"));
            }

            available = available.Where(row => row.Id == enabledBranchId);
        }

        var branches = await available.OrderBy(row => row.Name).ThenBy(row => row.Id)
            .Select(row => new WebDashboardBranch(row.Id, row.Name)).ToListAsync(token);
        if (branchId is int selected && !branches.Any(row => row.Id == selected))
        {
            return Result<WebDashboardDetails>.Failure(Error.NotFound("الفرع غير متاح.", "web_branch_unavailable"));
        }

        int? holdMinutes = null;
        if (branchId is int resolved)
        {
            scope.Bind(resolved);
            if (isOwner)
            {
                holdMinutes = await db.WebStoreSettings.AsNoTracking().Where(row => row.BranchId == resolved)
                    .Select(row => (int?)row.HoldMinutes).SingleOrDefaultAsync(token);
            }
        }

        var webPermissions = PermissionCatalog.All
            .Where(permission => permission.Scope == PermissionScope.Web && access.Has(permission.Code))
            .Select(permission => permission.Code).Order(StringComparer.Ordinal).ToArray();
        var summary = branchId is int reportBranch ? await reports.DashboardAsync(reportBranch, clock.UtcNow, token) : null;
        await transaction.CommitAsync(token);
        return Result<WebDashboardDetails>.Success(new(branchId, branchId is not null && branchId == enabledBranchId,
            holdMinutes, branches, webPermissions, summary));
    }
}
