using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Inventory;

namespace Elmahata.Application.Purchasing;

public sealed class PurchaseReturnListQuery
{
    public int? BranchId { get; init; }

    public int? SupplierId { get; init; }

    public long? PurchaseInvoiceId { get; init; }

    public DateTime? FromUtc { get; init; }

    public DateTime? ToUtc { get; init; }

    [MaxLength(60, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Search { get; init; }

    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 20;
}

public sealed class CreatePurchaseReturnLineRequest
{
    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long PurchaseInvoiceLineId { get; init; }

    /// <summary>Optional stock location for non-serial items; defaults to the original invoice line location.</summary>
    [EnumDataType(typeof(StockLocation), ErrorMessage = ValidationMessages.EnumValue)]
    public StockLocation? Location { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    /// <summary>Required for serial-tracked items; must match Quantity.</summary>
    public IReadOnlyList<long>? ProductUnitIds { get; init; }
}

public sealed class CreatePurchaseReturnRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? WalletAccountId { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long PurchaseInvoiceId { get; init; }

    public DateTime? ReturnDateUtc { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;

    /// <summary>Optional cash refund received immediately from the supplier against this return.</summary>
    [Range(typeof(decimal), "0", "1000000000", ErrorMessage = ValidationMessages.Range)]
    public decimal RefundAmount { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? PaymentMethodId { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? RefundReference { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MinLength(1, ErrorMessage = ValidationMessages.MinItems)]
    public IReadOnlyList<CreatePurchaseReturnLineRequest> Lines { get; init; } = [];
}

public sealed record PurchaseReturnSummary(
    long Id,
    string Number,
    int BranchId,
    string BranchName,
    long PurchaseInvoiceId,
    string PurchaseInvoiceNumber,
    int SupplierId,
    string SupplierName,
    DateTime ReturnDateUtc,
    decimal Total,
    long? RefundPaymentId,
    string Reason,
    DateTime CreatedAtUtc);

public sealed record PurchaseReturnUnitItem(
    long ProductUnitId,
    string Serial1,
    string? Serial2);

public sealed record PurchaseReturnLineDetails(
    long Id,
    long PurchaseInvoiceLineId,
    int VariantId,
    string VariantName,
    StockLocation Location,
    int Quantity,
    decimal UnitCost,
    decimal LineTotal,
    IReadOnlyList<PurchaseReturnUnitItem> Units);

public sealed record PurchaseReturnDetails(
    long Id,
    string Number,
    int BranchId,
    string BranchName,
    long PurchaseInvoiceId,
    string PurchaseInvoiceNumber,
    int SupplierId,
    string SupplierName,
    DateTime ReturnDateUtc,
    decimal Total,
    string Reason,
    long? RefundPaymentId,
    decimal RefundAmount,
    DateTime CreatedAtUtc,
    IReadOnlyList<PurchaseReturnLineDetails> Lines);