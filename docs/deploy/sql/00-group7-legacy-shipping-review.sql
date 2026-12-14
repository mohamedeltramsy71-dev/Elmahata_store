-- Group 7, phase 0. SQL Server. Run on a consistent backup or test copy.
-- The branch filter applies to all results. NULL includes every branch.
SET NOCOUNT ON;
DECLARE @BranchId int = NULL;

SELECT b.Id AS BranchId, b.IsActive AS BranchIsActive, a.StartedAtUtc AS FinanceStartedAtUtc
FROM dbo.Branches AS b
LEFT JOIN dbo.FinanceActivations AS a ON a.BranchId = b.Id
WHERE @BranchId IS NULL OR b.Id = @BranchId
ORDER BY b.Id;

-- Group 6 databases have no ShippingOrders table. Later versions classify by
-- the actual Group 7 invoice link. NULL does not imply a carrier or COD amount.
DECLARE @ShipmentJoin nvarchar(400) = CASE WHEN OBJECT_ID(N'dbo.ShippingOrders', N'U') IS NULL
    THEN N'OUTER APPLY (SELECT CAST(NULL AS bigint) AS Id) AS shipment'
    ELSE N'LEFT JOIN dbo.ShippingOrders AS shipment
               ON shipment.BranchId = i.BranchId AND shipment.SaleInvoiceId = i.Id'
END;

DECLARE @Report nvarchar(max) = N'
SELECT CASE WHEN shipment.Id IS NULL THEN ''LEGACY_DELIVERY'' ELSE ''LINKED_SHIPMENT'' END AS ReviewClass,
       i.BranchId, i.Id AS InvoiceId, i.Number AS InvoiceNumber, i.Status AS InvoiceStatus,
       i.PostedAtUtc, i.CustomerId, i.ShiftId, shipment.Id AS ShippingOrderId,
       i.GoodsNet, i.DeliveryFee, i.Total, i.PaidAtPosting,
       i.UsedAccountCreditAtPosting, i.ExchangeOffsetAtPosting, i.DueAtPosting,
       a.StartedAtUtc AS FinanceStartedAtUtc,
       CASE WHEN a.BranchId IS NULL THEN ''NOT_ACTIVATED''
            WHEN i.PostedAtUtc < a.StartedAtUtc THEN ''POSTED_BEFORE_ACTIVATION''
            ELSE ''POSTED_IN_FINANCE_PERIOD'' END AS FinancePeriod,
       receipts.ReceiptCount, receipts.DirectInvoiceReceipts,
       returns.ReturnCount, returns.GoodsRefund, returns.DeliveryFeeRefund, returns.ReturnCredit,
       returnPayments.ReturnPayoutCount, returnPayments.ReturnPayout,
       c.Id AS CancellationId, c.CancelledAtUtc,
       reversal.ReversalCount, reversal.ReceiptReversal
FROM dbo.SaleInvoices AS i
LEFT JOIN dbo.FinanceActivations AS a ON a.BranchId = i.BranchId
LEFT JOIN dbo.SaleCancellations AS c ON c.BranchId = i.BranchId AND c.SaleInvoiceId = i.Id
' + @ShipmentJoin + N'
OUTER APPLY (
    SELECT COUNT_BIG(*) AS ReceiptCount,
           COALESCE(SUM(p.Amount), 0) AS DirectInvoiceReceipts
    FROM dbo.CustomerPayments AS p
    WHERE p.BranchId = i.BranchId AND p.InvoiceId = i.Id AND p.Direction = 1
) AS receipts
OUTER APPLY (
    SELECT COUNT_BIG(*) AS ReturnCount,
           COALESCE(SUM(r.GoodsRefund), 0) AS GoodsRefund,
           COALESCE(SUM(r.DeliveryFeeRefund), 0) AS DeliveryFeeRefund,
           COALESCE(SUM(r.TotalCredit), 0) AS ReturnCredit
    FROM dbo.SaleReturns AS r
    WHERE r.BranchId = i.BranchId AND r.OriginalInvoiceId = i.Id
) AS returns
OUTER APPLY (
    SELECT COUNT_BIG(*) AS ReturnPayoutCount,
           COALESCE(SUM(p.Amount), 0) AS ReturnPayout
    FROM dbo.SaleReturns AS r
    JOIN dbo.CustomerPayments AS p ON p.BranchId = r.BranchId AND p.ReturnId = r.Id
    WHERE r.BranchId = i.BranchId AND r.OriginalInvoiceId = i.Id AND p.Direction = 2
) AS returnPayments
OUTER APPLY (
    SELECT COUNT_BIG(*) AS ReversalCount,
           COALESCE(SUM(p.Amount), 0) AS ReceiptReversal
    FROM dbo.CustomerPayments AS p
    WHERE p.BranchId = c.BranchId AND p.CancellationId = c.Id AND p.Direction = 2
) AS reversal
WHERE i.IsDelivery = 1 AND (@BranchId IS NULL OR i.BranchId = @BranchId)
ORDER BY ReviewClass, i.BranchId, i.PostedAtUtc, i.Id;';

EXEC sys.sp_executesql @Report, N'@BranchId int', @BranchId = @BranchId;
