/*
  Creates the runtime login of the API with the minimum permissions, and forbids it from
  changing or deleting append-only ledgers including finance, payroll, and shipping history.

  Run it AFTER the migrations (including AddWebContent),
  with an account that can create logins.
  No secret lives in this file: the names and the password come from sqlcmd variables.

  sqlcmd -S <server> -E -b -i 01-app-login.sql -v DbName="Elmahata" AppLogin="elmahata_app" AppPassword="<password>"

  The password must not contain a single quote. It is visible to other users of the machine while sqlcmd runs. Run it on a machine
  you control, and change the password afterwards if that is not the case.
  Safe to run again: it only adds what is missing and always re-applies the DENY.
*/
:on error exit

USE [master];
GO

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'$(AppLogin)')
BEGIN
    CREATE LOGIN [$(AppLogin)] WITH PASSWORD = N'$(AppPassword)', CHECK_POLICY = ON, CHECK_EXPIRATION = OFF;
END
GO

USE [$(DbName)];
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'$(AppLogin)')
BEGIN
    CREATE USER [$(AppLogin)] FOR LOGIN [$(AppLogin)] WITH DEFAULT_SCHEMA = [dbo];
END
GO

-- Data only: no creating, altering or dropping of tables.
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[dbo] TO [$(AppLogin)];
GO

-- The activity log is append only. DENY wins over the GRANT above.
DENY UPDATE, DELETE ON OBJECT::[dbo].[ActivityLogs] TO [$(AppLogin)];
GO

-- The stock ledger is append only too: a correction is a new movement, never an edit.
DENY UPDATE, DELETE ON OBJECT::[dbo].[StockMovements] TO [$(AppLogin)];
GO

-- The supplier ledger is append only: reversals and adjustments are new entries, never edits.
DENY UPDATE, DELETE ON OBJECT::[dbo].[SupplierEntries] TO [$(AppLogin)];
GO

-- The customer ledger is append only.
DENY UPDATE, DELETE ON OBJECT::[dbo].[CustomerEntries] TO [$(AppLogin)];
GO

-- Group 5 history. Balances, employees and categories remain writable.
DENY UPDATE, DELETE ON OBJECT::[dbo].[FinanceActivations] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[MoneyTransactions] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[MoneyEntries] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[Expenses] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[SalaryTerms] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[EmployeeAdvances] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[PayrollRuns] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[AdvanceDeductions] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[PayrollPayments] TO [$(AppLogin)];
GO

-- Group 6 immutable pricing, coupon distribution and benefit event history.
DENY UPDATE, DELETE ON OBJECT::[dbo].[CouponDistributions] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[CouponRecipients] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[PriceDocuments] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[PriceLines] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[DiscountAllocations] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[BenefitEvents] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[WebPriceReturns] TO [$(AppLogin)];
GO

-- Group 7 shipment and carrier history is append only.
DENY UPDATE, DELETE ON OBJECT::[dbo].[ShippingEvents] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[ShippingCustomerEffects] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[CarrierEntries] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[CarrierSettlements] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[CarrierAllocations] TO [$(AppLogin)];
GO

-- Group 8 history is append only. Directory rows may be retired but never deleted.
DENY UPDATE, DELETE ON OBJECT::[dbo].[ServiceOperations] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[ServiceTopUps] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[ServiceDayClosures] TO [$(AppLogin)];
DENY DELETE ON OBJECT::[dbo].[ServiceProviders] TO [$(AppLogin)];
DENY DELETE ON OBJECT::[dbo].[ServiceMachines] TO [$(AppLogin)];
GO

-- Store request identities and digests are immutable after insertion.
DENY UPDATE ON OBJECT::[dbo].[WebRequestKeys] ([BranchId], [PrincipalKind], [PrincipalKey], [Operation], [ClientKey], [RequestDigest]) TO [$(AppLogin)];
DENY DELETE ON OBJECT::[dbo].[WebRequestKeys] TO [$(AppLogin)];
DENY UPDATE ON OBJECT::[dbo].[WebGuestSessions] ([BranchId], [SessionHash], [ExpiresAtUtc]) TO [$(AppLogin)];
DENY DELETE ON OBJECT::[dbo].[WebGuestSessions] TO [$(AppLogin)];
GO

-- Check that the result is what we meant.
EXECUTE AS USER = N'$(AppLogin)';
SELECT
    HAS_PERMS_BY_NAME(N'dbo.ActivityLogs', N'OBJECT', N'INSERT') AS CanInsertLog,
    HAS_PERMS_BY_NAME(N'dbo.ActivityLogs', N'OBJECT', N'UPDATE') AS CanUpdateLog,
    HAS_PERMS_BY_NAME(N'dbo.ActivityLogs', N'OBJECT', N'DELETE') AS CanDeleteLog,
    HAS_PERMS_BY_NAME(N'dbo.StockMovements', N'OBJECT', N'INSERT') AS CanInsertMovements,
    HAS_PERMS_BY_NAME(N'dbo.StockMovements', N'OBJECT', N'UPDATE') AS CanUpdateMovements,
    HAS_PERMS_BY_NAME(N'dbo.StockMovements', N'OBJECT', N'DELETE') AS CanDeleteMovements,
    HAS_PERMS_BY_NAME(N'dbo.SupplierEntries', N'OBJECT', N'INSERT') AS CanInsertSupplierEntries,
    HAS_PERMS_BY_NAME(N'dbo.SupplierEntries', N'OBJECT', N'UPDATE') AS CanUpdateSupplierEntries,
    HAS_PERMS_BY_NAME(N'dbo.SupplierEntries', N'OBJECT', N'DELETE') AS CanDeleteSupplierEntries,
    HAS_PERMS_BY_NAME(N'dbo.CustomerEntries', N'OBJECT', N'INSERT') AS CanInsertCustomerEntries,
    HAS_PERMS_BY_NAME(N'dbo.CustomerEntries', N'OBJECT', N'UPDATE') AS CanUpdateCustomerEntries,
    HAS_PERMS_BY_NAME(N'dbo.CustomerEntries', N'OBJECT', N'DELETE') AS CanDeleteCustomerEntries,
    HAS_PERMS_BY_NAME(N'dbo.Users', N'OBJECT', N'UPDATE') AS CanUpdateUsers,
    HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'CREATE TABLE') AS CanCreateTables;
SELECT HistoryTable,
       HAS_PERMS_BY_NAME(N'dbo.' + HistoryTable, N'OBJECT', N'INSERT') AS CanInsert,
       HAS_PERMS_BY_NAME(N'dbo.' + HistoryTable, N'OBJECT', N'UPDATE') AS CanUpdate,
       HAS_PERMS_BY_NAME(N'dbo.' + HistoryTable, N'OBJECT', N'DELETE') AS CanDelete
FROM (VALUES
    (N'FinanceActivations'),
    (N'MoneyTransactions'),
    (N'MoneyEntries'),
    (N'Expenses'),
    (N'SalaryTerms'),
    (N'EmployeeAdvances'),
    (N'PayrollRuns'),
    (N'AdvanceDeductions'),
    (N'PayrollPayments'),
    (N'CouponDistributions'),
    (N'CouponRecipients'),
    (N'PriceDocuments'),
    (N'PriceLines'),
    (N'DiscountAllocations'),
    (N'BenefitEvents'),
    (N'WebPriceReturns'),
    (N'ShippingEvents'),
    (N'ShippingCustomerEffects'),
    (N'CarrierEntries'),
    (N'CarrierSettlements'),
    (N'CarrierAllocations'),
    (N'ServiceOperations'),
    (N'ServiceTopUps'),
    (N'ServiceDayClosures')
) AS history(HistoryTable);
REVERT;
GO

-- Payment proof evidence and review history. Run after the proof migration.
IF OBJECT_ID(N'dbo.WebPaymentProofEvents', N'U') IS NOT NULL
    DENY UPDATE, DELETE ON OBJECT::[dbo].[WebPaymentProofEvents] TO [$(AppLogin)];
IF OBJECT_ID(N'dbo.WebPaymentProofs', N'U') IS NOT NULL
BEGIN
    DENY DELETE ON OBJECT::[dbo].[WebPaymentProofs] TO [$(AppLogin)];
    DENY UPDATE ON OBJECT::[dbo].[WebPaymentProofs] ([BranchId], [OrderId], [MediaId], [DestinationWalletId],
        [DeclaredAmount], [TransferReference], [NormalizedReference], [SubmittedAtUtc]) TO [$(AppLogin)];
END;

-- Web receipts and refund obligations are immutable after posting.
IF OBJECT_ID(N'dbo.WebReceipts', N'U') IS NOT NULL
    DENY UPDATE, DELETE ON OBJECT::[dbo].[WebReceipts] TO [$(AppLogin)];
IF OBJECT_ID(N'dbo.WebRefundDues', N'U') IS NOT NULL
    DENY UPDATE, DELETE ON OBJECT::[dbo].[WebRefundDues] TO [$(AppLogin)];

-- The physical execution and serial snapshots are permanent.
IF OBJECT_ID(N'dbo.WebFulfillments', N'U') IS NOT NULL
    DENY UPDATE, DELETE ON OBJECT::[dbo].[WebFulfillments] TO [$(AppLogin)];
IF OBJECT_ID(N'dbo.WebFulfillmentLines', N'U') IS NOT NULL
    DENY UPDATE, DELETE ON OBJECT::[dbo].[WebFulfillmentLines] TO [$(AppLogin)];
IF OBJECT_ID(N'dbo.WebFulfillmentUnits', N'U') IS NOT NULL
    DENY UPDATE, DELETE ON OBJECT::[dbo].[WebFulfillmentUnits] TO [$(AppLogin)];

-- Additional immutable Group 9 order and accounting history.
DENY UPDATE, DELETE ON OBJECT::[dbo].[WebCorrections] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[WebReturnLines] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[WebReturnUnits] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[WebRefundPayments] TO [$(AppLogin)];
DENY UPDATE, DELETE ON OBJECT::[dbo].[WebOrderEvents] TO [$(AppLogin)];
