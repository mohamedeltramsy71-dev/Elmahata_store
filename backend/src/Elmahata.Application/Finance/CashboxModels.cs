using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Finance;

namespace Elmahata.Application.Finance;

public sealed class CashboxStatementQuery
{
    public DateTimeOffset? FromUtc { get; init; }

    public DateTimeOffset? ToUtcExclusive { get; init; }

    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 25;
}

public sealed class CashboxMovementRequest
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

public sealed class CashboxTransferRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long FromAccountId { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long ToAccountId { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? FromShiftId { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ToShiftId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal? Amount { get; init; }

    [CashAmount(ErrorMessage = ValidationMessages.CashAmount)]
    public decimal FeeAmount { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? FeeAccountId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record CashboxTransferEntry(long AccountId, long? ShiftId, EntryRole Role, decimal SignedAmount,
    decimal BalanceAfter);

public sealed record CashboxTransfer(long Id, int BranchId, string? Number, DateTime OccurredAtUtc, int ActorId,
    decimal Amount, decimal FeeAmount, string? Reason, IReadOnlyList<CashboxTransferEntry> Entries);

public sealed class CashboxReversalRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? FromShiftId { get; init; }

    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ToShiftId { get; init; }

    public bool RecoverFee { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record CashboxReversal(long Id, int BranchId, long OriginalTransactionId, MoneyTransactionKind Kind,
    string? Number, DateTime OccurredAtUtc, int ActorId, string? Reason, IReadOnlyList<CashboxTransferEntry> Entries);

public sealed record CashboxDrawer(long AccountId, int BranchId, int TerminalId, string Name, bool IsActive,
    long? OpenShiftId, decimal Balance);

public sealed record CashboxStatementLine(long EntryId, long TransactionId, MoneyTransactionKind Kind, EntryRole Role,
    string? Number, DateTime OccurredAtUtc, int ActorId, long? ShiftId, decimal SignedAmount, decimal BalanceAfter,
    string? Reason, string? Reference, long? CustomerPaymentId, long? SupplierPaymentId, SupplierMoneyEvent? SourceEvent);

public sealed record CashboxStatement(long AccountId, int BranchId, AccountKind Kind, string Name,
    DateTime? FromUtc, DateTime? ToUtcExclusive, decimal OpeningBalance, decimal Inflow, decimal Outflow,
    decimal ClosingBalance, PagedResult<CashboxStatementLine> Entries);

public sealed record CashboxMovement(long Id, int BranchId, long AccountId, long? ShiftId, MoneyTransactionKind Kind,
    string? Number, DateTime OccurredAtUtc, decimal SignedAmount, decimal BalanceAfter, string? Reason);
