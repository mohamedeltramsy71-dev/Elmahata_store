using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Purchasing;

namespace Elmahata.Application.Purchasing;

public sealed class SupplierPaymentListQuery
{
    public int? BranchId { get; init; }

    public int? SupplierId { get; init; }

    [EnumDataType(typeof(SupplierPaymentDirection), ErrorMessage = ValidationMessages.EnumValue)]
    public SupplierPaymentDirection? Direction { get; init; }

    [EnumDataType(typeof(SupplierPaymentStatus), ErrorMessage = ValidationMessages.EnumValue)]
    public SupplierPaymentStatus? Status { get; init; }

    public DateTime? FromUtc { get; init; }

    public DateTime? ToUtc { get; init; }

    [MaxLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class CreateSupplierPaymentRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? WalletAccountId { get; init; }

    /// <summary>Only for users who work in every branch.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int SupplierId { get; init; }

    [EnumDataType(typeof(SupplierPaymentDirection), ErrorMessage = ValidationMessages.EnumValue)]
    public SupplierPaymentDirection Direction { get; init; } = SupplierPaymentDirection.ToSupplier;

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int PaymentMethodId { get; init; }

    [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = ValidationMessages.Range)]
    public decimal Amount { get; init; }

    public DateTime? PaidAtUtc { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reference { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }
}

public sealed class VoidSupplierPaymentRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? WalletAccountId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record SupplierPaymentSummary(
    long Id,
    string Number,
    int BranchId,
    string BranchName,
    int SupplierId,
    string SupplierName,
    SupplierPaymentDirection Direction,
    int PaymentMethodId,
    string PaymentMethodName,
    decimal Amount,
    DateTime PaidAtUtc,
    SupplierPaymentStatus Status,
    DateTime CreatedAtUtc);

public sealed record SupplierPaymentDetails(
    long Id,
    string Number,
    int BranchId,
    string BranchName,
    int SupplierId,
    string SupplierName,
    SupplierPaymentDirection Direction,
    int PaymentMethodId,
    string PaymentMethodName,
    decimal Amount,
    DateTime PaidAtUtc,
    long? ShiftId,
    long? PurchaseInvoiceId,
    long? PurchaseReturnId,
    string? Reference,
    string? Notes,
    SupplierPaymentStatus Status,
    DateTime? VoidedAtUtc,
    string? VoidReason,
    DateTime CreatedAtUtc);