using Elmahata.API.Security;
using Elmahata.Application.Abstractions;
using Microsoft.AspNetCore.Http;

namespace Elmahata.IntegrationTests.Support;

/// <summary>
/// HTTP requests get the real user of their token. Code that a test calls directly
/// gets the user the test chose.
/// </summary>
public sealed class RequestAwareCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _accessor;
    private readonly HttpCurrentUser _requestUser;
    private readonly TestCurrentUser _testUser;

    public RequestAwareCurrentUser(IHttpContextAccessor accessor, TestCurrentUser testUser)
    {
        _accessor = accessor;
        _requestUser = new HttpCurrentUser(accessor);
        _testUser = testUser;
    }

    public bool IsAuthenticated => Current.IsAuthenticated;

    public int? UserId => Current.UserId;

    public int? BranchId => Current.BranchId;

    public bool HasAllBranchAccess => Current.HasAllBranchAccess;

    private ICurrentUser Current => _accessor.HttpContext is null ? _testUser : _requestUser;
}
