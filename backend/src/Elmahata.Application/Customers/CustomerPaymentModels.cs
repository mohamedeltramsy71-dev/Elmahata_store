using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Customers;
using Elmahata.Domain.Payments;

namespace Elmahata.Application.Customers;

public class CustomerMoneyRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string MachineKey { get; init; } = string.Empty;

    [MaxLength(100, ErrorMessage = ValidationMessages.MaxLength)]
    public string? WalletReference { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? WalletAccountId { get; init; }
}

public sealed class CreateCustomerPaymentRequest : CustomerMoneyRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int CustomerId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int PaymentMethodId { get; init; }

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal Amount { get; init; }

    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string? Reason { get; init; }
}

public sealed class VoidCustomerPaymentRequest : CustomerMoneyRequest
{
    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record CustomerPaymentDetails(
    long Id,
    string Number,
    int? CustomerId,
    int BranchId,
    long ShiftId,
    CustomerPaymentPurpose Purpose,
    CustomerPaymentDirection Direction,
    int PaymentMethodId,
    string PaymentMethodName,
    PaymentMethodKind PaymentMethodKind,
    decimal Amount,
    decimal? BalanceAfter,
    string? WalletReference,
    long? InvoiceId,
    long? ReversalOfPaymentId,
    long? ReversedByPaymentId,
    string? Reason,
    DateTime PostedAtUtc,
    int PostedById);
