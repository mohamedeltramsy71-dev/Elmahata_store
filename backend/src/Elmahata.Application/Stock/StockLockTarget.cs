namespace Elmahata.Application.Stock;

/// <summary>The kind of row a stock operation locks.</summary>
public enum StockRowKind
{
    Goods = 1,
    Storage = 2,
    BranchCost = 3,
    CompanyCost = 4,
    Damaged = 5,
}

/// <summary>One row to lock. The cost of the company belongs to no branch, so its branch is zero.</summary>
public readonly record struct StockLockTarget(int VariantId, int BranchId, StockRowKind Kind)
{
    public static StockLockTarget Goods(int variantId, int branchId) => new(variantId, branchId, StockRowKind.Goods);

    public static StockLockTarget Storage(int variantId, int branchId) => new(variantId, branchId, StockRowKind.Storage);

    public static StockLockTarget BranchCost(int variantId, int branchId) =>
        new(variantId, branchId, StockRowKind.BranchCost);

    public static StockLockTarget Damaged(int variantId, int branchId) => new(variantId, branchId, StockRowKind.Damaged);

    public static StockLockTarget CompanyCost(int variantId) => new(variantId, 0, StockRowKind.CompanyCost);
}
