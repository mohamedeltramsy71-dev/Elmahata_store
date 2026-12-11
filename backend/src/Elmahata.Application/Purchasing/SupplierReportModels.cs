using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Suppliers;

namespace Elmahata.Application.Purchasing;

public sealed class SupplierBalancesReportQuery
{
    public int? BranchId { get; init; }

    [EnumDataType(typeof(SupplierKind), ErrorMessage = ValidationMessages.EnumValue)]
    public SupplierKind? Kind { get; init; }

    public bool OnlyNonZero { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }
}

public sealed record SupplierBalanceReportRow(
    int SupplierId,
    SupplierKind Kind,
    string SupplierName,
    string? Phone,
    bool IsActive,
    decimal Balance);

public sealed record SupplierBalancesReport(
    int? BranchId,
    decimal TotalOwedToSuppliers,
    decimal TotalSupplierCredit,
    decimal NetBalance,
    IReadOnlyList<SupplierBalanceReportRow> Items);

public sealed class PurchasesReportQuery
{
    public int? BranchId { get; init; }

    public int? SupplierId { get; init; }

    public DateTime? FromUtc { get; init; }

    public DateTime? ToUtc { get; init; }
}

public sealed record SupplierPurchasesBreakdown(
    int SupplierId,
    string SupplierName,
    int InvoiceCount,
    decimal GrossPurchases,
    int ReturnCount,
    decimal TotalReturns,
    decimal NetPurchases,
    decimal TotalPaidToSupplier,
    decimal TotalRefundedFromSupplier);

public sealed record PurchasesReport(
    int? BranchId,
    DateTime? FromUtc,
    DateTime? ToUtc,
    int InvoiceCount,
    decimal GrossPurchases,
    decimal PaidAtCreationTotal,
    int ReturnCount,
    decimal TotalReturns,
    decimal NetPurchases,
    decimal TotalPaidToSuppliers,
    decimal TotalRefundedFromSuppliers,
    IReadOnlyList<SupplierPurchasesBreakdown> BySupplier);