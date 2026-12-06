namespace Elmahata.Application.Stock;

/// <summary>
/// The one order in which stock rows are locked, so that two operations never wait for each other.
/// By variant, then branch, then goods, storage and branch cost. The cost of the company comes last.
/// </summary>
public static class StockLockOrder
{
    public static IReadOnlyList<StockLockTarget> Sort(IEnumerable<StockLockTarget> targets)
    {
        ArgumentNullException.ThrowIfNull(targets);

        var distinct = targets.Distinct().ToList();

        foreach (var target in distinct)
        {
            Validate(target);
        }

        return distinct
            .OrderBy(target => target.Kind == StockRowKind.CompanyCost ? 1 : 0)
            .ThenBy(target => target.VariantId)
            .ThenBy(target => target.BranchId)
            .ThenBy(target => target.Kind)
            .ToList();
    }

    private static void Validate(StockLockTarget target)
    {
        if (!Enum.IsDefined(target.Kind))
        {
            throw new ArgumentException("The kind of the row is not known.", nameof(target));
        }

        if (target.VariantId <= 0)
        {
            throw new ArgumentException("A stock row needs a variant.", nameof(target));
        }

        var needsBranch = target.Kind != StockRowKind.CompanyCost;

        if (needsBranch ? target.BranchId <= 0 : target.BranchId != 0)
        {
            throw new ArgumentException(
                needsBranch ? "This row needs a branch." : "The cost of the company has no branch.",
                nameof(target));
        }
    }
}
