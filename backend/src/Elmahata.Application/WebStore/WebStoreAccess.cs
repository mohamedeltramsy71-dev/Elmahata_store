using Elmahata.Domain.WebStore;

namespace Elmahata.Application.WebStore;

public sealed class WebStoreAccess
{
    internal WebStoreAccess(int branchId, WebPrincipalKind principalKind, long principalKey, int? customerId)
    {
        BranchId = branchId;
        PrincipalKind = principalKind;
        PrincipalKey = principalKey;
        CustomerId = customerId;
    }

    public int BranchId { get; }
    public WebPrincipalKind PrincipalKind { get; }
    public long PrincipalKey { get; }
    public int? CustomerId { get; }

    public bool Owns(int branchId, int? accountId, long? guestSessionId)
    {
        if (branchId != BranchId)
        {
            return false;
        }

        return PrincipalKind switch
        {
            WebPrincipalKind.Customer => accountId == PrincipalKey && guestSessionId is null,
            WebPrincipalKind.Guest => guestSessionId == PrincipalKey && accountId is null,
            _ => false,
        };
    }
}
