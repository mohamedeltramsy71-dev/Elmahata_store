namespace Elmahata.Domain.Promotions;

public enum PromotionChannel : byte
{
    Store = 1,
    Web = 2,
}

public sealed record PromotionContext(
    PromotionChannel Channel, int BranchId, int? CustomerId, DateTimeOffset PricedAt);

public sealed class PromotionTerms
{
    public PromotionTerms(
        long promotionId, long versionId, PromotionChannel channel, int? branchId,
        DateTimeOffset startsAt, DateTimeOffset endsAt, DateTimeOffset? publishedAt,
        bool enabled = true, int? customerLimit = null, DateTimeOffset? supersededAt = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(promotionId);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(versionId);
        if (!Enum.IsDefined(channel) || branchId is <= 0 || customerLimit is <= 0 ||
            endsAt <= startsAt || (supersededAt.HasValue && (!publishedAt.HasValue || supersededAt < publishedAt)))
        {
            throw new ArgumentException("Invalid promotion scope, period, or customer limit.");
        }

        PromotionId = promotionId;
        VersionId = versionId;
        Channel = channel;
        BranchId = branchId;
        StartsAtUtc = startsAt.ToUniversalTime();
        EndsAtUtc = endsAt.ToUniversalTime();
        PublishedAtUtc = publishedAt?.ToUniversalTime();
        SupersededAtUtc = supersededAt?.ToUniversalTime();
        Enabled = enabled;
        CustomerLimit = customerLimit;
    }

    public long PromotionId { get; }
    public long VersionId { get; }
    public PromotionChannel Channel { get; }
    public int? BranchId { get; }
    public DateTimeOffset StartsAtUtc { get; }
    public DateTimeOffset EndsAtUtc { get; }
    public DateTimeOffset? PublishedAtUtc { get; }
    public DateTimeOffset? SupersededAtUtc { get; }
    public bool Enabled { get; }
    public int? CustomerLimit { get; }

    /// <param name="activeCustomerIds">Distinct customers with a live use across all versions of this campaign.</param>
    public bool IsEligible(PromotionContext context, IReadOnlySet<int> activeCustomerIds)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(activeCustomerIds);
        if (!Enabled || Channel != context.Channel || (BranchId.HasValue && BranchId != context.BranchId) ||
            PublishedAtUtc is not { } publishedAt || context.PricedAt < publishedAt ||
            context.PricedAt < StartsAtUtc || context.PricedAt >= EndsAtUtc ||
            (SupersededAtUtc is { } supersededAt && context.PricedAt >= supersededAt))
        {
            return false;
        }

        return CustomerLimit is not { } limit ||
            (context.CustomerId is > 0 && (activeCustomerIds.Contains(context.CustomerId.Value) || activeCustomerIds.Count < limit));
    }
}
