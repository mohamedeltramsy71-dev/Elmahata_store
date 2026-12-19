using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Finance;
using Elmahata.Domain.Payments;

namespace Elmahata.Application.Finance;

public abstract class FinanceReportQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? BranchId { get; init; }

    public DateTimeOffset? FromUtc { get; init; }

    public DateTimeOffset? ToUtcExclusive { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    [EnumDataType(typeof(FinancePeriod), ErrorMessage = ValidationMessages.EnumValue)]
    public FinancePeriod? Period { get; init; }

    public DateOnly? PeriodDate { get; init; }

    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int Page { get; init; } = 1;

    [Range(1, 100, ErrorMessage = ValidationMessages.Range)]
    public int PageSize { get; init; } = 25;
}

public sealed class FinanceMovementsQuery : FinanceReportQuery
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? AccountId { get; init; }

    [EnumDataType(typeof(AccountKind), ErrorMessage = ValidationMessages.EnumValue)]
    public AccountKind? AccountKind { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? PaymentMethodId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? ActorId { get; init; }

    [EnumDataType(typeof(MoneyTransactionKind), ErrorMessage = ValidationMessages.EnumValue)]
    public MoneyTransactionKind? Kind { get; init; }
}

public sealed record FinanceMovementRow(long EntryId, long TransactionId, string? Number, int ActorId, DateTime OccurredAtUtc,
    MoneyTransactionKind Kind, EntryRole Role, long AccountId, string AccountName, AccountKind AccountKind,
    int? PaymentMethodId, long? ShiftId, decimal SignedAmount, long? ReversalOfId, string? Reference, string? Reason,
    long? CustomerPaymentId, long? SupplierPaymentId, long? CarrierSettlementId = null, string? CarrierSettlementNumber = null);

public sealed record FinanceMovementsReport(int BranchId, DateTime? FromUtc, DateTime? ToUtcExclusive,
    decimal Inflow, decimal Outflow, decimal NetMovement, PagedResult<FinanceMovementRow> Entries,
    decimal CarrierSettlementNet = 0m);

public sealed class FinanceCutoverQuery : FinanceReportQuery
{
    [Range(1, 100000, ErrorMessage = ValidationMessages.Range)]
    public int LegacyPage { get; init; } = 1;
}

public enum LegacyFinanceSource { CustomerPayment = 1, SupplierPayment, SupplierVoid }

public sealed record LegacyFinanceMovement(LegacyFinanceSource Source, long PaymentId, string Number,
    DateTime OccurredAtUtc, decimal SignedAmount, int PaymentMethodId, PaymentMethodKind PaymentMethodKind,
    long? ShiftId, int? DrawerTerminalId);

public sealed record FinanceCutoverReport(int BranchId, DateTime? FromUtc, DateTime? ToUtcExclusive, DateTime? ActivatedAtUtc,
    PagedResult<LegacyFinanceMovement> LegacyEntries, decimal OpeningFunding, decimal LedgerOperatingInflow,
    FinanceMovementsReport Ledger);

public enum EmployeeFinanceEvent
{
    Advance = 1,
    AdvanceReversed,
    PayrollApproved,
    PayrollPayment,
    PayrollPaymentReversed,
}

public sealed class EmployeeFinanceQuery : FinanceReportQuery
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int? EmployeeId { get; init; }

    [EnumDataType(typeof(EmployeeFinanceEvent), ErrorMessage = ValidationMessages.EnumValue)]
    public EmployeeFinanceEvent? Kind { get; init; }
}

public sealed record EmployeeFinanceRow(EmployeeFinanceEvent Kind, long DocumentId, long? TransactionId, long? PayrollRunId,
    int EmployeeId, string EmployeeName, int ActorId, DateTime OccurredAtUtc, decimal Amount, decimal AdvanceDeducted);

public sealed record EmployeeFinanceTotals(decimal AdvancesPaid, decimal AdvancesReturned, decimal GrossSalaryApproved,
    decimal AdvanceDeducted, decimal PayrollPaid, decimal PayrollReturned);

public sealed record EmployeeFinanceReport(int BranchId, DateTime? FromUtc, DateTime? ToUtcExclusive,
    EmployeeFinanceTotals Totals, PagedResult<EmployeeFinanceRow> Entries);
