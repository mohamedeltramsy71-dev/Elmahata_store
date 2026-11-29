using Elmahata.Application.Abstractions;

namespace Elmahata.IntegrationTests.Support;

/// <summary>A current user that each test can change. It starts anonymous.</summary>
public sealed class TestCurrentUser : ICurrentUser
{
    public bool IsAuthenticated { get; set; }

    public int? UserId { get; set; }

    public int? BranchId { get; set; }

    public bool HasAllBranchAccess { get; set; }

    public void Reset()
    {
        IsAuthenticated = false;
        UserId = null;
        BranchId = null;
        HasAllBranchAccess = false;
    }
}
