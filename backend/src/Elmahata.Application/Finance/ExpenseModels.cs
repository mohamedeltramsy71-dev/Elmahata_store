using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Finance;

namespace Elmahata.Application.Finance;

public sealed class CreateExpenseRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int CategoryId { get; init; }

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

public sealed record PostedExpense(long Id, int BranchId, int CategoryId, string CategoryName, ExpenseKind Kind,
    long TransactionId, string? Number, long AccountId, long? ShiftId, decimal SignedAmount, decimal BalanceAfter,
    DateTime RecognizedAtUtc, int ActorId, string? Reason, long? ReversalOfExpenseId);

public sealed class ReverseExpenseRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed class ExpenseListQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? CategoryId { get; init; }

    [EnumDataType(typeof(ExpenseKind), ErrorMessage = ValidationMessages.EnumValue)]
    public ExpenseKind? Kind { get; init; }

    public DateTimeOffset? FromUtc { get; init; }
    public DateTimeOffset? ToUtcExclusive { get; init; }

    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 25;
}

public sealed record ExpenseHistoryRow(long Id, int CategoryId, string CategoryName, ExpenseKind Kind,
    decimal SignedAmount, DateTime RecognizedAtUtc, int ActorId, long? MoneyTransactionId, long? PayrollRunId,
    long? ReversalOfExpenseId, string? Number, long? AccountId, long? ShiftId, string? Reason);

public sealed record ExpenseCategoryTotal(int CategoryId, string Name, int Count, decimal NetAmount);

public sealed record ExpenseReport(int BranchId, DateTime? FromUtc, DateTime? ToUtcExclusive, decimal NetAmount,
    IReadOnlyList<ExpenseCategoryTotal> Categories, PagedResult<ExpenseHistoryRow> Entries);
