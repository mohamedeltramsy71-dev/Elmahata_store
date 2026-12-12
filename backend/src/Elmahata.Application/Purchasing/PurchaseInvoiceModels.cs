using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;
using Elmahata.Domain.Purchasing;

namespace Elmahata.Application.Purchasing;

public sealed class PurchaseInvoiceListQuery
{
    public int? BranchId { get; init; }

    public int? SupplierId { get; init; }

    [EnumDataType(typeof(PurchaseInvoiceStatus), ErrorMessage = ValidationMessages.EnumValue)]
    public PurchaseInvoiceStatus? Status { get; init; }

    public DateTime? FromUtc { get; init; }

    public DateTime? ToUtc { get; init; }

    [MaxLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class CreatePurchaseInvoiceUnitRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(80, ErrorMessage = ValidationMessages.MaxLength)]
    public string Serial1 { get; init; } = string.Empty;

    [MaxLength(80, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Serial2 { get; init; }

    [EnumDataType(typeof(ProductUnitCondition), ErrorMessage = ValidationMessages.EnumValue)]
    public ProductUnitCondition Condition { get; init; } = ProductUnitCondition.New;

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? ConditionNotes { get; init; }

    public DateTime? WarrantyEndsAtUtc { get; init; }
}

public sealed class CreatePurchaseInvoiceLineRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int VariantId { get; init; }

    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation Location { get; init; } = StockLocation.Goods;

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    [Range(typeof(decimal), "0.01", "1000000000", ErrorMessage = ValidationMessages.Range)]
    public decimal UnitCost { get; init; }

    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = ValidationMessages.Range)]
    public decimal? NewSalePrice { get; init; }

    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = ValidationMessages.Range)]
    public decimal? NewMinSalePrice { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }

    public IReadOnlyList<CreatePurchaseInvoiceUnitRequest>? Units { get; init; }
}

public sealed class CreatePurchaseInvoiceRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? WalletAccountId { get; init; }

    /// <summary>Only for users who work in every branch.</summary>
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int SupplierId { get; init; }

    [MaxLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string? SupplierInvoiceNo { get; init; }

    public DateTime? InvoiceDateUtc { get; init; }

    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = ValidationMessages.Range)]
    public decimal PaidAtCreation { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? PaymentMethodId { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? PaymentReference { get; init; }

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Notes { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MinLength(1, ErrorMessage = ValidationMessages.MinItems)]
    public IReadOnlyList<CreatePurchaseInvoiceLineRequest> Lines { get; init; } = [];
}

public sealed class CancelPurchaseInvoiceRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? WalletAccountId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record PurchaseInvoiceSummary(
    long Id,
    string Number,
    int BranchId,
    string BranchName,
    int SupplierId,
    string SupplierName,
    string? SupplierInvoiceNo,
    DateTime InvoiceDateUtc,
    decimal Total,
    decimal PaidAtCreation,
    PurchaseInvoiceStatus Status,
    DateTime CreatedAtUtc);

public sealed record PurchaseInvoiceLineDetails(
    long Id,
    int VariantId,
    string VariantName,
    StockLocation Location,
    int Quantity,
    decimal UnitCost,
    decimal LineTotal,
    int ReturnedQuantity,
    decimal? AppliedSalePrice,
    decimal? AppliedMinSalePrice,
    string? Notes);

public sealed record PurchaseInvoiceDetails(
    long Id,
    string Number,
    int BranchId,
    string BranchName,
    int SupplierId,
    string SupplierName,
    string? SupplierInvoiceNo,
    DateTime InvoiceDateUtc,
    decimal Total,
    decimal PaidAtCreation,
    int? PaymentMethodId,
    string? PaymentMethodName,
    long? SupplierPaymentId,
    PurchaseInvoiceStatus Status,
    DateTime? CancelledAtUtc,
    string? CancelReason,
    string? Notes,
    DateTime CreatedAtUtc,
    IReadOnlyList<PurchaseInvoiceLineDetails> Lines);