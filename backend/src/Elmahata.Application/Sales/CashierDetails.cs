using Elmahata.Application.Shipping;

namespace Elmahata.Application.Sales;

public sealed record CashierItem(
    int VariantId,
    int ProductId,
    string ProductName,
    string DisplayName,
    bool IsSerialTracked,
    decimal SalePrice,
    decimal MinimumSalePrice,
    string? PrimaryCode,
    int AvailableQuantity);

public sealed record CashierLookupResult(int BranchId, CashierItem Item, long? ProductUnitId);

public sealed record SalePreviewLine(
    int LineNo,
    int VariantId,
    string DisplayName,
    int Quantity,
    decimal CatalogUnitPrice,
    decimal ChargedUnitPrice,
    decimal MinimumUnitPrice,
    decimal GrossAmount,
    decimal LineDiscount,
    decimal AllocatedInvoiceDiscount,
    decimal NetAmount,
    int AvailableQuantity,
    bool IsStockShort,
    bool RequiresSerialSelection,
    bool IsBelowMinimum,
    SalePromotionLine? Promotion = null);

public sealed record SalePreview(
    int BranchId,
    int? CustomerId,
    IReadOnlyList<SalePreviewLine> Lines,
    decimal GrossGoods,
    decimal LineDiscountTotal,
    decimal InvoiceDiscountTotal,
    decimal GoodsNet,
    decimal DeliveryFee,
    decimal Total,
    bool CanOverrideMinimum,
    string? QuoteFingerprint = null,
    ShippingQuote? Shipping = null);
