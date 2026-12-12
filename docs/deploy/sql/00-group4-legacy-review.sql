-- Run on the target database before AddCustomersAndSales.
-- Use verified customer records and original sale evidence to resolve any results.
SELECT [Id] AS [AccountId], [CustomerId], [IsDeleted]
FROM [dbo].[CustomerAccounts]
ORDER BY [CustomerId], [Id];

SELECT [Id] AS [ProductUnitId], [BranchId], [VariantId], [SaleLineId], [SoldAtUtc]
FROM [dbo].[ProductUnits]
WHERE [SaleLineId] IS NOT NULL
ORDER BY [BranchId], [Id];
