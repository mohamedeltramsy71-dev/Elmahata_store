using Elmahata.Domain.Sales;

namespace Elmahata.Application.Customers;

public sealed record CustomerItem(int Id, string FullName, string Phone, bool IsActive);

public sealed record CustomerCreation(CustomerItem Customer, bool Created);

public sealed record CustomerDetails(
    CustomerItem Customer,
    int InvoiceCount,
    decimal Purchases,
    decimal AmountReceived,
    decimal AmountRefunded,
    decimal Returns,
    decimal Balance);

public sealed record CustomerInvoiceItem(
    long Id,
    int BranchId,
    string Number,
    DateTime PostedAtUtc,
    decimal Total,
    decimal PaidAtPosting,
    decimal DueAtPosting,
    SaleInvoiceStatus Status);
