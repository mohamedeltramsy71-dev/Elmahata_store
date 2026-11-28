using Elmahata.Application.Abstractions;

namespace Elmahata.UnitTests.Fakes;

public sealed class FakeCurrentUser : ICurrentUser
{
    public bool IsAuthenticated { get; set; }

    public int? UserId { get; set; }

    public int? BranchId { get; set; }

    public bool HasAllBranchAccess { get; set; }
}
