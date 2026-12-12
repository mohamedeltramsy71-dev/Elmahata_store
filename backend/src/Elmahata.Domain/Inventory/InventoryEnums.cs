namespace Elmahata.Domain.Inventory;

public enum StockLocation : byte
{
    Goods = 1,
    Storage = 2,
    Damaged = 3,
}

public enum StockMovementType : byte
{
    OpeningBalance = 1,
    PurchaseIn = 2,
    SaleOut = 3,
    SaleReturnIn = 4,
    PurchaseReturnOut = 5,
    AdjustmentIn = 6,
    AdjustmentOut = 7,
    StocktakeIn = 8,
    StocktakeOut = 9,
    TransferIn = 10,
    TransferOut = 11,
}

public enum ProductUnitCondition : byte
{
    New = 1,
    Used = 2,
}

public enum ProductUnitStatus : byte
{
    InStock = 1,
    Sold = 2,
    ReturnedToSupplier = 3,
    Defective = 4,
    WrittenOff = 5,
}

public enum StockCountScope : byte
{
    Full = 1,
    Category = 2,
    Selected = 3,
}

public enum StockCountStatus : byte
{
    Counting = 1,
    Posted = 2,
    Cancelled = 3,
}
