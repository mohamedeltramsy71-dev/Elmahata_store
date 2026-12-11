namespace Elmahata.Domain.Purchasing;

public enum PurchaseInvoiceStatus : byte
{
    Posted = 1,
    Cancelled = 2,
}

public enum SupplierPaymentDirection : byte
{
    ToSupplier = 1,
    FromSupplier = 2,
}

public enum SupplierPaymentStatus : byte
{
    Posted = 1,
    Voided = 2,
}
