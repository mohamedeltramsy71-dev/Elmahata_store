-- Run on the restored, migrated review database. Each result row requires investigation.
SET NOCOUNT ON;

SELECT 'price_line_discount' AS Issue, line.Id AS RecordId, line.PriceDocumentId,
       line.BaseUnitPrice * line.Quantity - line.NetAmount AS Expected,
       COALESCE(discounts.Amount, 0) AS Actual
FROM dbo.PriceLines AS line
OUTER APPLY (
    SELECT SUM(allocation.Amount) AS Amount
    FROM dbo.DiscountAllocations AS allocation WHERE allocation.PriceLineId = line.Id
) AS discounts
WHERE line.BaseUnitPrice * line.Quantity - line.NetAmount <> COALESCE(discounts.Amount, 0);

SELECT 'price_document_totals' AS Issue, doc.Id AS PriceDocumentId, doc.BranchId,
       doc.GoodsGross, lines.Gross AS LineGross, doc.GoodsNet, lines.Net AS LineNet,
       invoice.Total AS SaleTotal, doc.Total AS PriceTotal
FROM dbo.PriceDocuments AS doc
LEFT JOIN dbo.SaleInvoices AS invoice ON invoice.Id = doc.SaleInvoiceId
OUTER APPLY (
    SELECT SUM(line.BaseUnitPrice * line.Quantity) AS Gross, SUM(line.NetAmount) AS Net
    FROM dbo.PriceLines AS line WHERE line.PriceDocumentId = doc.Id
) AS lines
WHERE lines.Gross IS NULL OR doc.GoodsGross <> lines.Gross OR doc.GoodsNet <> lines.Net
   OR (doc.SaleInvoiceId IS NOT NULL AND
       (invoice.BranchId <> doc.BranchId OR invoice.Total <> doc.Total OR invoice.GoodsNet <> doc.GoodsNet));

SELECT 'cashier_price_line_link' AS Issue, price.Id AS PriceLineId, price.PriceDocumentId,
       price.SaleInvoiceLineId
FROM dbo.PriceLines AS price
JOIN dbo.PriceDocuments AS doc ON doc.Id = price.PriceDocumentId
LEFT JOIN dbo.SaleInvoiceLines AS line ON line.Id = price.SaleInvoiceLineId
WHERE (doc.Channel = 1 AND (line.Id IS NULL OR line.InvoiceId <> doc.SaleInvoiceId
       OR line.[LineNo] <> price.[LineNo] OR line.VariantId <> price.VariantId OR line.Quantity <> price.Quantity
       OR line.CatalogUnitPrice <> price.BaseUnitPrice OR line.ChargedUnitPrice <> price.ChargedUnitPrice
       OR line.NetAmount <> price.NetAmount))
   OR (doc.Channel = 2 AND price.SaleInvoiceLineId IS NOT NULL);

SELECT 'benefit_event_status' AS Issue, benefit.Id AS BenefitUseId, benefit.Status, lastEvent.ToStatus
FROM dbo.BenefitUses AS benefit
OUTER APPLY (
    SELECT TOP (1) entry.ToStatus
    FROM dbo.BenefitEvents AS entry WHERE entry.BenefitUseId = benefit.Id
    ORDER BY entry.OccurredAtUtc DESC, entry.Id DESC
) AS lastEvent
WHERE lastEvent.ToStatus IS NULL OR lastEvent.ToStatus <> benefit.Status;

SELECT 'coupon_duplicate_live_use' AS Issue, CouponId, AccountId, COUNT_BIG(*) AS LiveUses
FROM dbo.BenefitUses
WHERE CouponId IS NOT NULL AND (Status = 2 OR (Status = 1 AND ReservedUntilUtc > SYSUTCDATETIME()))
GROUP BY CouponId, AccountId
HAVING COUNT_BIG(*) > 1;

SELECT 'excess_web_return' AS Issue, line.PriceDocumentId, line.Id AS PriceLineId, line.Quantity,
       SUM(CONVERT(bigint, returned.Quantity)) AS ReturnedQuantity
FROM dbo.WebPriceReturns AS returned
JOIN dbo.PriceLines AS line ON line.Id = returned.PriceLineId
GROUP BY line.PriceDocumentId, line.Id, line.Quantity
HAVING SUM(CONVERT(bigint, returned.Quantity)) > line.Quantity;

WITH PendingWebStock AS (
    SELECT doc.BranchId, line.VariantId, SUM(CONVERT(bigint, line.Quantity)) AS PendingQuantity
    FROM dbo.WebBenefitReservations AS hold
    JOIN dbo.PriceDocuments AS doc ON doc.Id = hold.PriceDocumentId
    JOIN dbo.PriceLines AS line ON line.PriceDocumentId = doc.Id
    WHERE hold.Status = 1
    GROUP BY doc.BranchId, line.VariantId
)
SELECT 'pending_stock_shortfall' AS Issue, pending.BranchId, pending.VariantId,
       pending.PendingQuantity, COALESCE(stock.ReservedQuantity, 0) AS ReservedQuantity
FROM PendingWebStock AS pending
LEFT JOIN dbo.StockLevels AS stock ON stock.BranchId = pending.BranchId AND stock.VariantId = pending.VariantId
WHERE pending.PendingQuantity > COALESCE(stock.ReservedQuantity, 0);
