using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Payments;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Sales;

public class SalePeriodQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CashierId { get; init; }
}

public class SaleInvoiceFilter : SalePeriodQuery
{
    [StringLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Number { get; init; }

    [StringLength(30, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Phone { get; init; }

    [StringLength(128, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Barcode { get; init; }

    [EnumDataType(typeof(PaymentMethodKind), ErrorMessage = ValidationMessages.EnumValue)]
    public PaymentMethodKind? PaymentKind { get; init; }

    [EnumDataType(typeof(SaleInvoiceStatus), ErrorMessage = ValidationMessages.EnumValue)]
    public SaleInvoiceStatus? Status { get; init; }
}

public sealed class SaleInvoiceListQuery : SaleInvoiceFilter
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 200, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 50;
}

public sealed record SaleInvoiceRow(
    long Id, string Number, int BranchId, string BranchName, int CashierId, string CashierName,
    string? CustomerName, string? CustomerPhone, DateTime PostedAtUtc, SaleInvoiceStatus Status,
    decimal Total, decimal Paid, decimal Due, decimal UsedAccountCredit, decimal ExchangeOffset);

public sealed record CashierInvoiceTotal(int CashierId, string CashierName, int InvoiceCount, decimal Total, decimal Paid);

public sealed record InvoicePaymentTotal(
    int CashierId, int PaymentMethodId, string PaymentMethodName, PaymentMethodKind PaymentKind, decimal Amount);

public sealed record SaleInvoiceList(
    PagedResult<SaleInvoiceRow> Invoices,
    IReadOnlyList<CashierInvoiceTotal> Cashiers,
    IReadOnlyList<InvoicePaymentTotal> Payments);
