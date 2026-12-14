namespace Elmahata.Domain.Numbering;

public enum DocumentType : byte
{
    SaleInvoice = 1,
    PurchaseInvoice = 2,
    SaleReturn = 3,
    PurchaseReturn = 4,
    ShippingOrder = 5,
    WebOrder = 6,
    Exchange = 7,
    ProductCode = 8,
    StockCount = 9,
    SupplierPayment = 10,
    CustomerPayment = 11,
    MoneyTransaction = 12,
    PayrollRun = 13,
    CarrierSettlement = 14,
}
