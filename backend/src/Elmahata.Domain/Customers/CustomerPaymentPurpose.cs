namespace Elmahata.Domain.Customers;

public enum CustomerPaymentPurpose
{
    InvoiceReceipt = 1,
    AccountCollection = 2,
    ReturnRefund = 3,
    ExchangeDifference = 4,
    CreditRefund = 5,
    Reversal = 6,
}
