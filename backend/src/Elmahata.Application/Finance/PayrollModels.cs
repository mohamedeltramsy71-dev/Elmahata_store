using System.ComponentModel.DataAnnotations;
using Elmahata.Application.Common;
using Elmahata.Domain.Finance;

namespace Elmahata.Application.Finance;

public sealed class PayrollMonthRequest
{
    [Range(1, int.MaxValue, ErrorMessage = ValidationMessages.Range)]
    public int EmployeeId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    public DateOnly? SalaryMonth { get; init; }
}

public sealed record PayrollPreviewDetails(int EmployeeId, int BranchId, DateOnly SalaryMonth, DateOnly DueDate,
    decimal GrossSalary, decimal AdvanceDeducted, decimal NetPayable, decimal EligibleAdvanceRemaining,
    IReadOnlyList<AdvanceAllocation> Allocations);

public sealed record PayrollDeductionDetails(long AdvanceId, decimal Amount);

public sealed record PayrollApprovalReceipt(long Id, string Number);

public sealed record PayrollDetails(long Id, int BranchId, int EmployeeId, string EmployeeName, DateOnly SalaryMonth,
    DateOnly DueDate, decimal GrossSalary, decimal AdvanceDeducted, decimal NetPayable, string Number,
    DateTime ApprovedAtUtc, int ApprovedById, IReadOnlyList<PayrollDeductionDetails> Deductions,
    decimal PaidAmount, decimal RemainingPayable, IReadOnlyList<PayrollPaymentDetails> Payments);

public sealed class PayrollPaymentRequest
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

public sealed class ReversePayrollPaymentRequest
{
    [Range(typeof(long), "1", "9223372036854775807", ErrorMessage = ValidationMessages.Range)]
    public long? ShiftId { get; init; }

    [Required(ErrorMessage = ValidationMessages.Required)]
    [MaxLength(300, ErrorMessage = ValidationMessages.MaxLength)]
    public string Reason { get; init; } = string.Empty;
}

public sealed record PayrollPaymentReceipt(long Id, long TransactionId, string? Number);

public sealed record PayrollPaymentDetails(long Id, long PayrollRunId, long TransactionId, string? Number,
    decimal Amount, DateTime PaidAtUtc, int PaidById, long? ReversalTransactionId);

public sealed record EmployeePayrollMonth(long Id, int BranchId, string Number, DateOnly SalaryMonth, DateOnly DueDate,
    decimal GrossSalary, decimal AdvanceDeducted, decimal NetPayable, decimal PaidAmount, decimal RemainingPayable,
    IReadOnlyList<PayrollPaymentDetails> Payments);

public sealed record EmployeeStatement(int EmployeeId, decimal RemainingPayable, decimal OutstandingAdvances,
    IReadOnlyList<SalaryTermDetails> SalaryTerms, IReadOnlyList<EmployeeAdvanceDetails> Advances,
    IReadOnlyList<EmployeePayrollMonth> PayrollMonths);
