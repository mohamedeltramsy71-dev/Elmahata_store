-- Group 5 closeout. SQL Server. Read only, after the Group 5 migration.
-- Run on a restored copy. An empty result means these reconciliation checks passed.
SET NOCOUNT ON;

;WITH EntryChain AS (
    SELECT e.BranchId, e.Id, e.SignedAmount, e.BalanceAfter,
           LAG(e.BalanceAfter, 1, CONVERT(decimal(18, 2), 0)) OVER
               (PARTITION BY e.BranchId, e.AccountId ORDER BY e.Id) AS PreviousBalance
    FROM dbo.MoneyEntries e
), PayrollTotals AS (
    SELECT r.BranchId, r.Id, r.GrossSalary, r.AdvanceDeducted, r.NetPayable,
           COALESCE(d.Total, 0) AS Deducted, COALESCE(p.Total, 0) AS ActivePaid,
           COALESCE(e.SignedAmount, 0) AS SalaryExpense
    FROM dbo.PayrollRuns r
    OUTER APPLY (SELECT SUM(d.Amount) AS Total FROM dbo.AdvanceDeductions d WHERE d.PayrollRunId = r.Id) d
    OUTER APPLY (
        SELECT SUM(p.Amount) AS Total
        FROM dbo.PayrollPayments p
        WHERE p.PayrollRunId = r.Id AND NOT EXISTS (
            SELECT 1 FROM dbo.MoneyTransactions x WHERE x.BranchId = p.BranchId AND x.ReversalOfId = p.MoneyTransactionId
        )
    ) p
    LEFT JOIN dbo.Expenses e ON e.BranchId = r.BranchId AND e.PayrollRunId = r.Id AND e.ExpenseKind = 3
), AdvanceTotals AS (
    SELECT a.BranchId, a.Id, a.Amount, COALESCE(d.Total, 0) AS Deducted, x.Id AS ReversalId
    FROM dbo.EmployeeAdvances a
    OUTER APPLY (SELECT SUM(d.Amount) AS Total FROM dbo.AdvanceDeductions d WHERE d.AdvanceId = a.Id) d
    LEFT JOIN dbo.MoneyTransactions x ON x.BranchId = a.BranchId AND x.ReversalOfId = a.MoneyTransactionId
)
SELECT 'ACCOUNT_BALANCE' AS Issue, a.BranchId, a.Id AS RecordId
FROM dbo.MoneyAccounts a
OUTER APPLY (
    SELECT TOP (1) e.BalanceAfter FROM dbo.MoneyEntries e
    WHERE e.BranchId = a.BranchId AND e.AccountId = a.Id ORDER BY e.Id DESC
) lastEntry
WHERE a.Balance <> COALESCE(lastEntry.BalanceAfter, 0)
UNION ALL
SELECT 'ENTRY_CHAIN', BranchId, Id FROM EntryChain WHERE BalanceAfter <> PreviousBalance + SignedAmount
UNION ALL
SELECT 'PAYROLL_DEDUCTIONS', BranchId, Id FROM PayrollTotals WHERE Deducted <> AdvanceDeducted
UNION ALL
SELECT 'PAYROLL_OVERPAID', BranchId, Id FROM PayrollTotals WHERE ActivePaid > NetPayable
UNION ALL
SELECT 'PAYROLL_EXPENSE', BranchId, Id FROM PayrollTotals WHERE SalaryExpense <> GrossSalary
UNION ALL
SELECT 'ADVANCE_DEDUCTIONS', BranchId, Id FROM AdvanceTotals WHERE Deducted > Amount OR (ReversalId IS NOT NULL AND Deducted > 0)
ORDER BY BranchId, Issue, RecordId;
