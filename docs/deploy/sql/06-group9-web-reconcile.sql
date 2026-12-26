-- Run on a restored copy or during a write pause after applying Group 9.
-- A healthy database returns zero rows. The query never changes data.
SET NOCOUNT ON;

WITH Issues AS (
    SELECT N'web_receipt_ledger' AS Issue, receipt.BranchId, receipt.Id AS EntityId
    FROM dbo.WebReceipts AS receipt
    LEFT JOIN dbo.MoneyEntries AS entry ON entry.TransactionId = receipt.MoneyTransactionId
    GROUP BY receipt.BranchId, receipt.Id
    HAVING COUNT_BIG(entry.Id) <> 1
        OR SUM(CASE WHEN entry.BranchId = receipt.BranchId AND entry.AccountId = receipt.WalletAccountId
                    AND entry.SignedAmount = receipt.Amount THEN 1 ELSE 0 END) <> 1
    UNION ALL
    SELECT N'web_refund_ledger', refund.BranchId, refund.Id
    FROM dbo.WebRefundPayments AS refund
    LEFT JOIN dbo.MoneyEntries AS entry ON entry.TransactionId = refund.MoneyTransactionId
    GROUP BY refund.BranchId, refund.Id
    HAVING COUNT_BIG(entry.Id) <> 1
        OR SUM(CASE WHEN entry.BranchId = refund.BranchId AND entry.AccountId = refund.AccountId
                    AND entry.SignedAmount = -refund.Amount THEN 1 ELSE 0 END) <> 1
    UNION ALL
    SELECT N'web_refund_due_overapplied', due.BranchId, due.Id
    FROM dbo.WebRefundDues AS due
    OUTER APPLY (SELECT SUM(payment.Amount) AS Amount FROM dbo.WebRefundPayments AS payment WHERE payment.DueId = due.Id) AS paid
    OUTER APPLY (SELECT SUM(balance.AppliedFromLateReceipt) AS Amount FROM dbo.WebRefusalBalances AS balance
                 WHERE balance.LateReceiptDueId = due.Id) AS refusal_offsets
    WHERE COALESCE(paid.Amount, 0) + COALESCE(refusal_offsets.Amount, 0) > due.DueAmount
    UNION ALL
    SELECT N'web_fulfillment_shipment', fulfillment.BranchId, fulfillment.Id
    FROM dbo.WebFulfillments AS fulfillment
    JOIN dbo.ShippingOrders AS shipment ON shipment.Id = fulfillment.ShippingOrderId
    JOIN dbo.WebOrderAttempts AS attempt ON attempt.Id = fulfillment.AttemptId
    OUTER APPLY (SELECT SUM(line.NetAmount) AS Amount FROM dbo.WebFulfillmentLines AS line
                 WHERE line.FulfillmentId = fulfillment.Id) AS goods
    WHERE shipment.BranchId <> fulfillment.BranchId OR attempt.BranchId <> fulfillment.BranchId
       OR attempt.OrderId <> fulfillment.OrderId OR shipment.PriceDocumentId IS NULL
       OR shipment.PriceDocumentId <> attempt.PriceDocumentId OR goods.Amount IS NULL
       OR goods.Amount <> shipment.GoodsNet
    UNION ALL
    SELECT N'web_return_total', correction.BranchId, correction.Id
    FROM dbo.WebCorrections AS correction
    OUTER APPLY (SELECT SUM(line.NetRefund) AS Amount FROM dbo.WebReturnLines AS line
                 WHERE line.CorrectionId = correction.Id) AS returned
    WHERE returned.Amount IS NULL OR returned.Amount <> correction.GoodsRefund
)
SELECT Issue, BranchId, EntityId FROM Issues ORDER BY Issue, BranchId, EntityId;
