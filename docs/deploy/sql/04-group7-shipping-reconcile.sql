-- Run after AddShippingSettlementSchema on a consistent restored or test database.
-- An empty result means that these checks found no differences.
SET NOCOUNT ON;

WITH Ledger AS (
    SELECT e.Id, e.BranchId, e.CompanyId, e.BalanceAfter,
        SUM(e.SignedAmount) OVER (
            PARTITION BY e.BranchId, e.CompanyId ORDER BY e.Id ROWS UNBOUNDED PRECEDING
        ) AS RunningBalance
    FROM dbo.CarrierEntries AS e
),
CarrierTotals AS (
    SELECT BranchId, CompanyId, SUM(SignedAmount) AS ExpectedBalance
    FROM dbo.CarrierEntries
    GROUP BY BranchId, CompanyId
),
SettlementTotals AS (
    SELECT SettlementId, COUNT_BIG(*) AS AllocationCount, SUM(AppliedAmount) AS ExpectedNet
    FROM dbo.CarrierAllocations
    GROUP BY SettlementId
),
MoneyTotals AS (
    SELECT TransactionId, BranchId, COUNT_BIG(*) AS EntryCount, SUM(SignedAmount) AS PostedNet
    FROM dbo.MoneyEntries
    GROUP BY TransactionId, BranchId
),
Issues AS (
    SELECT 'carrier_balance' AS Issue, b.BranchId, b.CompanyId, CAST(NULL AS bigint) AS RecordId,
           COALESCE(t.ExpectedBalance, 0) AS ExpectedAmount, b.Balance AS ActualAmount
    FROM dbo.CarrierBranchBalances AS b
    LEFT JOIN CarrierTotals AS t ON t.BranchId = b.BranchId AND t.CompanyId = b.CompanyId
    WHERE b.Balance <> COALESCE(t.ExpectedBalance, 0)

    UNION ALL
    SELECT 'carrier_running_balance', e.BranchId, e.CompanyId, e.Id, e.RunningBalance, e.BalanceAfter
    FROM Ledger AS e
    WHERE e.RunningBalance <> e.BalanceAfter

    UNION ALL
    SELECT 'settlement_allocations', s.BranchId, s.CompanyId, s.Id, COALESCE(a.ExpectedNet, 0), s.NetAmount
    FROM dbo.CarrierSettlements AS s
    LEFT JOIN SettlementTotals AS a ON a.SettlementId = s.Id
    WHERE a.AllocationCount IS NULL OR a.ExpectedNet <> s.NetAmount

    UNION ALL
    SELECT 'settlement_money', s.BranchId, s.CompanyId, s.Id, s.NetAmount, m.PostedNet
    FROM dbo.CarrierSettlements AS s
    LEFT JOIN dbo.MoneyTransactions AS tx ON tx.Id = s.MoneyTransactionId AND tx.BranchId = s.BranchId
    LEFT JOIN MoneyTotals AS m ON m.TransactionId = tx.Id AND m.BranchId = tx.BranchId
    WHERE (s.NetAmount = 0 AND s.MoneyTransactionId IS NOT NULL)
       OR (s.NetAmount <> 0 AND (tx.Id IS NULL OR tx.Kind <> 13 OR m.EntryCount IS NULL OR m.EntryCount <> 1 OR m.PostedNet <> s.NetAmount))

    UNION ALL
    SELECT 'settlement_reversal_account', s.BranchId, s.CompanyId, s.Id, originalEntry.AccountId, reversalEntry.AccountId
    FROM dbo.CarrierSettlements AS s
    JOIN dbo.CarrierSettlements AS original ON original.Id = s.ReversalOfId AND original.BranchId = s.BranchId
    LEFT JOIN dbo.MoneyTransactions AS reversal ON reversal.Id = s.MoneyTransactionId AND reversal.BranchId = s.BranchId
    LEFT JOIN dbo.MoneyEntries AS originalEntry ON originalEntry.TransactionId = original.MoneyTransactionId AND originalEntry.BranchId = s.BranchId
    LEFT JOIN dbo.MoneyEntries AS reversalEntry ON reversalEntry.TransactionId = reversal.Id AND reversalEntry.BranchId = s.BranchId
    WHERE s.NetAmount <> 0 AND (originalEntry.Id IS NULL OR reversalEntry.Id IS NULL
        OR originalEntry.AccountId <> reversalEntry.AccountId OR reversal.ReversalOfId IS NULL
        OR reversal.ReversalOfId <> original.MoneyTransactionId OR reversalEntry.Role <> 6)

    UNION ALL
    SELECT 'allocation_ledger', a.BranchId, a.CompanyId, a.Id, -a.AppliedAmount, e.SignedAmount
    FROM dbo.CarrierAllocations AS a
    LEFT JOIN dbo.CarrierEntries AS e ON e.AllocationId = a.Id
    WHERE e.Id IS NULL OR e.SignedAmount <> -a.AppliedAmount
       OR (a.OriginalAllocationId IS NULL AND e.Kind <> 4)
       OR (a.OriginalAllocationId IS NOT NULL AND e.Kind <> 5)

    UNION ALL
    SELECT 'allocation_reversal', a.BranchId, a.CompanyId, a.Id, -original.AppliedAmount, a.AppliedAmount
    FROM dbo.CarrierAllocations AS a
    JOIN dbo.CarrierSettlements AS s ON s.Id = a.SettlementId
    LEFT JOIN dbo.CarrierAllocations AS original ON original.Id = a.OriginalAllocationId
    LEFT JOIN dbo.CarrierEntries AS originalEntry ON originalEntry.AllocationId = original.Id
    LEFT JOIN dbo.CarrierEntries AS reversalEntry ON reversalEntry.AllocationId = a.Id
    WHERE (s.ReversalOfId IS NULL AND a.OriginalAllocationId IS NOT NULL)
       OR (s.ReversalOfId IS NOT NULL AND (original.Id IS NULL OR original.SettlementId <> s.ReversalOfId
           OR a.AppliedAmount <> -original.AppliedAmount OR originalEntry.Id IS NULL
           OR reversalEntry.ReversalOfId IS NULL OR reversalEntry.ReversalOfId <> originalEntry.Id))

    UNION ALL
    SELECT 'settlement_reversal_coverage', s.BranchId, s.CompanyId, s.Id, -original.NetAmount, s.NetAmount
    FROM dbo.CarrierSettlements AS s
    JOIN dbo.CarrierSettlements AS original ON original.Id = s.ReversalOfId
    LEFT JOIN SettlementTotals AS a ON a.SettlementId = s.Id
    LEFT JOIN SettlementTotals AS beforeReversal ON beforeReversal.SettlementId = original.Id
    WHERE original.ReversalOfId IS NOT NULL OR s.NetAmount <> -original.NetAmount
       OR COALESCE(a.AllocationCount, 0) <> COALESCE(beforeReversal.AllocationCount, 0)

    UNION ALL
    SELECT 'shipping_customer_effect', effect.BranchId, shipment.CompanyId, effect.Id,
           effect.SignedAmount, e.SignedAmount
    FROM dbo.ShippingCustomerEffects AS effect
    JOIN dbo.ShippingOrders AS shipment ON shipment.Id = effect.ShippingOrderId
    LEFT JOIN dbo.CustomerEntries AS e ON e.ShippingEffectId = effect.Id
    WHERE e.Id IS NULL OR e.SignedAmount <> effect.SignedAmount OR e.Kind <> effect.Kind + 5
)
SELECT Issue, BranchId, CompanyId, RecordId, ExpectedAmount, ActualAmount
FROM Issues
ORDER BY Issue, BranchId, CompanyId, RecordId;
