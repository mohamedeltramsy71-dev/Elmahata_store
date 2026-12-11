namespace Elmahata.Domain.Suppliers;

public enum SupplierKind : byte
{
    Company = 1,
    Individual = 2,
}

public enum SupplierEntryType : byte
{
    OpeningBalance = 1,
    PurchaseInvoice = 2,
    PurchaseReturn = 3,
    Payment = 4,
    Refund = 5,
    Adjustment = 6,
    InvoiceCancellation = 7,
    PaymentVoid = 8,
}
