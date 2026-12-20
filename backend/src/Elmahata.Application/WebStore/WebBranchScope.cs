namespace Elmahata.Application.WebStore;

/// <summary>Branch of a validated store operation in the current DI scope.</summary>
public sealed class WebBranchScope
{
    public int? BranchId { get; private set; }
    internal WebStoreAccess? Access { get; private set; }

    internal WebStoreAccess Bind(WebStoreAccess access)
    {
        Bind(access.BranchId);
        if (Access is not null &&
            (Access.PrincipalKind != access.PrincipalKind || Access.PrincipalKey != access.PrincipalKey))
        {
            throw new InvalidOperationException("A store scope cannot change principal.");
        }

        return Access ??= access;
    }

    internal void Bind(int branchId)
    {
        if (BranchId is int previous && previous != branchId)
        {
            throw new InvalidOperationException("A store scope cannot change branch.");
        }

        BranchId = branchId;
    }
}
