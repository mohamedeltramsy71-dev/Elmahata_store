namespace Elmahata.Application.Sales;

public interface ISaleDocumentFiles
{
    byte[] InvoiceListExcel(IReadOnlyList<SaleInvoiceRow> invoices);
    byte[] InvoiceListPdf(IReadOnlyList<SaleInvoiceRow> invoices);
    byte[] ReceiptPdf(SaleReceipt receipt);
}
