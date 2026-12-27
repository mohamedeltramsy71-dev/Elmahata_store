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

-- Runtime identity must be a dedicated, correctly mapped SQL login.
IF NOT EXISTS (SELECT 1 FROM sys.database_principals
               WHERE name=N'$(AppLogin)' AND sid=SUSER_SID(N'$(AppLogin)') AND type='S')
    THROW 51001, 'Runtime login mapping is invalid.', 1;
IF EXISTS (SELECT 1 FROM sys.database_role_members
           WHERE member_principal_id=DATABASE_PRINCIPAL_ID(N'$(AppLogin)'))
    THROW 51002, 'Runtime user must not belong to a database role.', 1;
IF IS_SRVROLEMEMBER(N'sysadmin', N'$(AppLogin)') <> 0
   OR EXISTS (SELECT 1 FROM sys.server_role_members
              WHERE member_principal_id=SUSER_ID(N'$(AppLogin)'))
    THROW 51003, 'Runtime login must not belong to a server role.', 1;
IF SUSER_SID(N'$(AppLogin)') = (SELECT owner_sid FROM sys.databases WHERE database_id=DB_ID())
    THROW 51004, 'Runtime login must not own the database.', 1;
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


-- Migration metadata is written only by the separate migration identity.
DENY INSERT, UPDATE, DELETE ON OBJECT::[dbo].[__EFMigrationsHistory] TO [$(AppLogin)];
GO

-- Verify effective permissions after ALL grants and denials.
DECLARE @History TABLE (Name sysname PRIMARY KEY);
INSERT INTO @History VALUES
    (N'ActivityLogs'),
    (N'StockMovements'),
    (N'SupplierEntries'),
    (N'CustomerEntries'),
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
    (N'ServiceDayClosures'),
    (N'WebPaymentProofEvents'),
    (N'WebReceipts'),
    (N'WebRefundDues'),
    (N'WebFulfillments'),
    (N'WebFulfillmentLines'),
    (N'WebFulfillmentUnits'),
    (N'WebCorrections'),
    (N'WebReturnLines'),
    (N'WebReturnUnits'),
    (N'WebRefundPayments'),
    (N'WebOrderEvents');
DECLARE @ImmutableColumns TABLE (TableName sysname, ColumnName sysname);
INSERT INTO @ImmutableColumns VALUES
    (N'WebRequestKeys',N'BranchId'),(N'WebRequestKeys',N'PrincipalKind'),
    (N'WebRequestKeys',N'PrincipalKey'),(N'WebRequestKeys',N'Operation'),
    (N'WebRequestKeys',N'ClientKey'),(N'WebRequestKeys',N'RequestDigest'),
    (N'WebGuestSessions',N'BranchId'),(N'WebGuestSessions',N'SessionHash'),
    (N'WebGuestSessions',N'ExpiresAtUtc'),
    (N'WebPaymentProofs',N'BranchId'),(N'WebPaymentProofs',N'OrderId'),
    (N'WebPaymentProofs',N'MediaId'),(N'WebPaymentProofs',N'DestinationWalletId'),
    (N'WebPaymentProofs',N'DeclaredAmount'),(N'WebPaymentProofs',N'TransferReference'),
    (N'WebPaymentProofs',N'NormalizedReference'),(N'WebPaymentProofs',N'SubmittedAtUtc');
DECLARE @MutableColumns TABLE (TableName sysname, ColumnName sysname);
INSERT INTO @MutableColumns VALUES
    (N'WebRequestKeys',N'ResourceId'),(N'WebRequestKeys',N'ResultCode'),
    (N'WebGuestSessions',N'RevokedAtUtc'),(N'WebPaymentProofs',N'Status'),
    (N'WebPaymentProofs',N'ReviewedAtUtc');
DECLARE @DeniedDeletes TABLE (Name sysname);
INSERT INTO @DeniedDeletes VALUES
    (N'WebRequestKeys'),(N'WebGuestSessions'),(N'WebPaymentProofs'),
    (N'ServiceProviders'),(N'ServiceMachines');
DECLARE @Failed bit=0;
EXECUTE AS USER=N'$(AppLogin)';
BEGIN TRY
    IF EXISTS (SELECT 1 FROM @History
        WHERE ISNULL(HAS_PERMS_BY_NAME(N'dbo.'+Name,'OBJECT','SELECT'),-1)<>1
           OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.'+Name,'OBJECT','INSERT'),-1)<>1
           OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.'+Name,'OBJECT','UPDATE'),-1)<>0
           OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.'+Name,'OBJECT','DELETE'),-1)<>0)
        SET @Failed=1;
    -- Column grants can override a table-level DENY.
    IF EXISTS (SELECT 1 FROM @History h JOIN sys.columns c ON c.object_id=OBJECT_ID(N'dbo.'+h.Name)
        WHERE ISNULL(HAS_PERMS_BY_NAME(N'dbo.'+h.Name,'OBJECT','UPDATE',c.name,'COLUMN'),-1)<>0)
        SET @Failed=1;
    IF EXISTS (SELECT 1 FROM @ImmutableColumns
        WHERE ISNULL(HAS_PERMS_BY_NAME(N'dbo.'+TableName,'OBJECT','UPDATE',ColumnName,'COLUMN'),-1)<>0)
        SET @Failed=1;
    IF EXISTS (SELECT 1 FROM @MutableColumns
        WHERE ISNULL(HAS_PERMS_BY_NAME(N'dbo.'+TableName,'OBJECT','UPDATE',ColumnName,'COLUMN'),-1)<>1)
        SET @Failed=1;
    IF EXISTS (SELECT 1 FROM @DeniedDeletes
        WHERE ISNULL(HAS_PERMS_BY_NAME(N'dbo.'+Name,'OBJECT','DELETE'),-1)<>0)
        SET @Failed=1;
    IF ISNULL(HAS_PERMS_BY_NAME(N'dbo.__EFMigrationsHistory','OBJECT','INSERT'),-1)<>0
       OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.__EFMigrationsHistory','OBJECT','UPDATE'),-1)<>0
       OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.__EFMigrationsHistory','OBJECT','DELETE'),-1)<>0
       OR ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','CREATE TABLE'),-1)<>0
       OR ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','CONTROL'),-1)<>0
       OR ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','ALTER ANY USER'),-1)<>0
       OR ISNULL(HAS_PERMS_BY_NAME(DB_NAME(),'DATABASE','ALTER ANY ROLE'),-1)<>0
       OR ISNULL(HAS_PERMS_BY_NAME(N'dbo','SCHEMA','ALTER'),-1)<>0
       OR ISNULL(HAS_PERMS_BY_NAME(N'dbo.Users','OBJECT','UPDATE'),-1)<>1
        SET @Failed=1;
END TRY
BEGIN CATCH
    REVERT;
    THROW;
END CATCH;
REVERT;
IF @Failed=1
    THROW 51005, 'Runtime permission verification failed. Do not deploy.', 1;
SELECT COUNT(*) AS ProtectedHistoryTables, N'PASSED' AS RuntimePermissionVerification FROM @History;
GO
