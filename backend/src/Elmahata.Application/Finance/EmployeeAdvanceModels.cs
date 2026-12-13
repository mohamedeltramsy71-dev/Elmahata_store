using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;

namespace Elmahata.Application.Finance;

public sealed class CreateEmployeeAdvanceRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long AccountId { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? Amount { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed class ReverseEmployeeAdvanceRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record EmployeeAdvanceDetails(long Id, int EmployeeId, int BranchId, decimal Amount,
    decimal Outstanding, DateTime PaidAtUtc, long TransactionId, long? ReversalTransactionId, int ApprovedById, string Reason);

public sealed record AdvanceReversalReceipt(long AdvanceId, long TransactionId, string? Number, DateTime ReversedAtUtc);
