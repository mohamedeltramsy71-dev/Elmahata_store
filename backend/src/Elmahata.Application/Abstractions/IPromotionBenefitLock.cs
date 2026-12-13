namespace Elmahata.Application.Abstractions;

public interface IPromotionBenefitLock
{
    /// <summary>Acquires the existing web price document before the campaign and coupon locks.</summary>
    Task AcquireWebDocumentAsync(long documentId, int branchId, CancellationToken cancellationToken = default);

    /// <summary>Acquires the campaign, coupon and use locks in that order in the active transaction.</summary>
    /// <param name="branchId">A branch id, or null when locking global campaigns for administration.</param>
    Task AcquireAsync(int? branchId, IEnumerable<long> promotionIds, IEnumerable<long> couponIds, IEnumerable<long> useIds,
        CancellationToken cancellationToken = default);
}
