using Elmahata.Application.Abstractions;
using Elmahata.Application.Authorization;
using Elmahata.Application.Common;
using Elmahata.Application.Users;
using Elmahata.Domain.Identity;
using Microsoft.EntityFrameworkCore;

namespace Elmahata.Application.WebStore;

public sealed class WebStaffDirectory(IAppDbContext db, UserReader reader, UserService users)
{
    public Task<PagedResult<UserListItem>> ListAsync(UserListQuery query, CancellationToken token) =>
        reader.ListAsync(new UserListQuery
        {
            UserType = UserType.WebStaff, Search = query.Search, IsActive = query.IsActive,
            Page = query.Page, PageSize = query.PageSize,
        }, token);

    public async Task<Result<UserDetails>> GetAsync(int id, CancellationToken token) =>
        await IsWebStaffAsync(id, token) ? await reader.GetAsync(id, token) : Result<UserDetails>.Failure(NotFound);

    public Task<Result<CreatedUser>> CreateAsync(CreateUserRequest request, CancellationToken token) =>
        request.UserType == UserType.WebStaff
            ? users.CreateAsync(request, token)
            : Task.FromResult(Result<CreatedUser>.Failure(Error.Validation("اختر نوع موظف موقع.", "web_staff_type_required")));

    public async Task<Result<UserDetails>> SetPermissionsAsync(int id, SetUserPermissionsRequest request, CancellationToken token) =>
        await IsWebStaffAsync(id, token)
            ? await users.SetPermissionsAsync(id, request, token)
            : Result<UserDetails>.Failure(NotFound);

    public static IReadOnlyList<PermissionDefinition> AvailablePermissions() => PermissionCatalog.All
        .Where(permission => permission.Scope == PermissionScope.Web && !permission.IsOwnerOnly)
        .ToArray();

    private Task<bool> IsWebStaffAsync(int id, CancellationToken token) =>
        db.Users.AnyAsync(row => row.Id == id && row.UserType == UserType.WebStaff, token);

    private static readonly Error NotFound = Error.NotFound("موظف الموقع غير موجود.", "web_staff_not_found");
}
