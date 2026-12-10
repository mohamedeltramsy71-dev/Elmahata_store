/*
  Creates the runtime login of the API with the minimum permissions, and forbids it from
  changing or deleting the activity log and the stock ledger (StockMovements).

  Run it AFTER the migrations (ActivityLogs and StockMovements must exist), with an account that can create logins.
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

-- Check that the result is what we meant.
EXECUTE AS USER = N'$(AppLogin)';
SELECT
    HAS_PERMS_BY_NAME(N'dbo.ActivityLogs', N'OBJECT', N'INSERT') AS CanInsertLog,
    HAS_PERMS_BY_NAME(N'dbo.ActivityLogs', N'OBJECT', N'UPDATE') AS CanUpdateLog,
    HAS_PERMS_BY_NAME(N'dbo.ActivityLogs', N'OBJECT', N'DELETE') AS CanDeleteLog,
    HAS_PERMS_BY_NAME(N'dbo.StockMovements', N'OBJECT', N'INSERT') AS CanInsertMovements,
    HAS_PERMS_BY_NAME(N'dbo.StockMovements', N'OBJECT', N'UPDATE') AS CanUpdateMovements,
    HAS_PERMS_BY_NAME(N'dbo.StockMovements', N'OBJECT', N'DELETE') AS CanDeleteMovements,
    HAS_PERMS_BY_NAME(N'dbo.Users', N'OBJECT', N'UPDATE') AS CanUpdateUsers,
    HAS_PERMS_BY_NAME(DB_NAME(), N'DATABASE', N'CREATE TABLE') AS CanCreateTables;
REVERT;
GO
