using Elmahata.Domain.Common;

namespace Elmahata.Domain.Finance;

public enum MoneyTransactionKind
{
    Opening = 1, Deposit, Withdrawal, Transfer, CustomerPayment, SupplierPayment,
    DirectExpense, EmployeeAdvance, PayrollPayment, CountAdjustment, Reversal, FeeRefund,
    CarrierSettlement = 13,
    WebReceipt = 14,
    WebRefund = 15,
}

public enum SupplierMoneyEvent { Posted = 1, Voided = 2 }

public enum ExpenseKind { Direct = 1, TransferFee, Salary }

public sealed class FinanceActivation : IBranchOwned, IAppendOnly
{
    public int BranchId { get; set; }

    public DateTime StartedAtUtc { get; set; }

    public int ActivatedById { get; set; }

    public string Reason { get; set; } = string.Empty;
}

public sealed class MoneyAccount : IBranchOwned
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public AccountKind Kind { get; set; }

    public string Name { get; set; } = string.Empty;

    public int? TerminalId { get; set; }

    public int? PaymentMethodId { get; set; }

    public string? WalletKey { get; set; }

    public decimal Balance { get; set; }

    public bool IsActive { get; set; } = true;

    public byte[] RowVersion { get; set; } = null!;
}

public sealed class MoneyTransaction : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public MoneyTransactionKind Kind { get; set; }

    public string? Number { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public int ActorId { get; set; }

    public long? CustomerPaymentId { get; set; }

    public long? SupplierPaymentId { get; set; }

    public SupplierMoneyEvent? SourceEvent { get; set; }

    public long? ReversalOfId { get; set; }

    public string? Reason { get; set; }

    public string? Reference { get; set; }
}

public sealed class MoneyEntry : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public long TransactionId { get; set; }

    public int LineNo { get; set; }

    public long AccountId { get; set; }

    public long? ShiftId { get; set; }

    public EntryRole Role { get; set; }

    public decimal SignedAmount { get; set; }

    public decimal BalanceAfter { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}

public sealed class ExpenseCategory : IBranchOwned
{
    public Elmahata.Domain.Branches.Branch Branch { get; set; } = null!;

    public int Id { get; set; }

    public int BranchId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string NormalizedName { get; set; } = string.Empty;

    public ExpenseKind? SystemKind { get; set; }

    public bool IsActive { get; set; } = true;
}

public sealed class Expense : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public int CategoryId { get; set; }

    public string CategoryNameSnapshot { get; set; } = string.Empty;

    public ExpenseKind ExpenseKind { get; set; }

    public decimal SignedAmount { get; set; }

    public DateTime RecognizedAtUtc { get; set; }

    public int CreatedById { get; set; }

    public long? MoneyTransactionId { get; set; }

    public long? PayrollRunId { get; set; }

    public long? ReversalOfExpenseId { get; set; }

    public string? Notes { get; set; }
}

public sealed class Employee
{
    public int Id { get; set; }

    public int UserId { get; set; }

    public bool IsActive { get; set; } = true;

    public byte[] RowVersion { get; set; } = null!;
}

public sealed class SalaryTerm : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public int EmployeeId { get; set; }

    public DateOnly EffectiveMonth { get; set; }

    public decimal MonthlySalary { get; set; }

    public int PayDay { get; set; }

    public int CreatedById { get; set; }

    public DateTime CreatedAtUtc { get; set; }
}

public sealed class EmployeeAdvance : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public int EmployeeId { get; set; }

    public decimal Amount { get; set; }

    public DateTime PaidAtUtc { get; set; }

    public long MoneyTransactionId { get; set; }

    public int ApprovedById { get; set; }

    public string Reason { get; set; } = string.Empty;
}

public sealed class PayrollRun : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public int EmployeeId { get; set; }

    public long SalaryTermId { get; set; }

    public DateOnly SalaryMonth { get; set; }

    public DateOnly DueDate { get; set; }

    public string EmployeeNameSnapshot { get; set; } = string.Empty;

    public decimal GrossSalary { get; set; }

    public decimal AdvanceDeducted { get; set; }

    public decimal NetPayable { get; set; }

    public string Number { get; set; } = string.Empty;

    public DateTime ApprovedAtUtc { get; set; }

    public int ApprovedById { get; set; }
}

public sealed class AdvanceDeduction : IBranchOwned, IAppendOnly
{
    public int BranchId { get; set; }

    public long PayrollRunId { get; set; }

    public long AdvanceId { get; set; }

    public int EmployeeId { get; set; }

    public decimal Amount { get; set; }
}

public sealed class PayrollPayment : IBranchOwned, IAppendOnly
{
    public long Id { get; set; }

    public int BranchId { get; set; }

    public long PayrollRunId { get; set; }

    public long MoneyTransactionId { get; set; }

    public decimal Amount { get; set; }

    public DateTime PaidAtUtc { get; set; }

    public int PaidById { get; set; }
}
