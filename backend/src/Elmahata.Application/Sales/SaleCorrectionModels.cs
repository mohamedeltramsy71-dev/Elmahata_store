using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Sales;

namespace Elmahata.Application.Sales;

public class SaleReturnRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string MachineKey { get; init; } = string.Empty;

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long InvoiceId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public IReadOnlyList<SaleReturnLineRequest?> Lines { get; init; } = [];

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;

    public bool RefundDeliveryFee { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? DeliveryRefundReason { get; init; }

    public PostSalePaymentRequest? Refund { get; init; }
}

public sealed class SaleReturnLineRequest
{
    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long OriginalSaleLineId { get; init; }

    [Range(1, 1_000_000, ErrorMessage = ValidationMessages.Range)]
    public int Quantity { get; init; }

    [EnumDataType(typeof(SaleReturnDisposition), ErrorMessage = ValidationMessages.EnumValue)]
    public SaleReturnDisposition Disposition { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;

    [MaxLength(500, ErrorMessage = ValidationMessages.MaxLength)]
    public string? ConditionNotes { get; init; }

    public IReadOnlyList<long>? SaleLineUnitIds { get; init; }
}

public sealed class PostExchangeRequest : SaleReturnRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    public PostSaleRequest Replacement { get; init; } = null!;
}

public sealed class CancelSaleRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string MachineKey { get; init; } = string.Empty;

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;

    public bool ConfirmRefund { get; init; }

    public IReadOnlyList<CancelPaymentReference?>? WalletRefunds { get; init; }
}

public sealed class CancelPaymentReference
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? WalletAccountId { get; init; }

    [Range(1, long.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public long PaymentId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string WalletReference { get; init; } = string.Empty;
}

public sealed record SaleReturnDetails(
    long Id, string Number, long OriginalInvoiceId, int BranchId, long ShiftId, int? CustomerId,
    DateTime PostedAtUtc, decimal GoodsRefund, decimal DeliveryFeeRefund, decimal TotalCredit,
    string Reason, string? RefundNumber, decimal RefundedAmount, IReadOnlyList<SaleReturnLineDetails> Lines);

public sealed record SaleReturnLineDetails(
    long Id, long OriginalSaleLineId, int Quantity, SaleReturnDisposition Disposition,
    decimal NetRefund, string Reason, string? ConditionNotes, IReadOnlyList<long> SaleLineUnitIds);

public sealed record ExchangeDetails(
    long Id, string Number, int BranchId, long ShiftId, long ReturnId,
    long ReplacementInvoiceId, decimal OffsetAmount, decimal Total, decimal Paid, decimal RefundedAmount, decimal Due);

public sealed record ExchangeResult(ExchangeDetails? Exchange, ChangedSalePricing? PriceChange);

public sealed record SaleCancellationDetails(long Id, long SaleInvoiceId, string Number, DateTime CancelledAtUtc, decimal RefundedAmount);
