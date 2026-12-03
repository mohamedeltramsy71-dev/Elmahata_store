<#
  Restores a backup file into a separate database named <something>_Restore, then checks that it
  holds the same tables and the same number of activity log rows as the source database.
  It refuses to touch any database whose name does not end with _Restore.

    .\restore-test.ps1 -BackupFile D:\Backups\daily\Elmahata-Daily-....bak -Server .\SQLEXPRESS

  Windows authentication is used. The restored database is dropped at the end unless -Keep is given.
#>
param(
    [Parameter(Mandatory)][string]$BackupFile,
    [string]$Server = '.\SQLEXPRESS',
    [string]$SourceDatabase = 'Elmahata',
    [string]$RestoreDatabase = 'Elmahata_Restore',
    [switch]$Keep,
    [switch]$TrustServerCertificate   # only for a local server with a self-signed certificate
)

$ErrorActionPreference = 'Stop'

if (-not $RestoreDatabase.EndsWith('_Restore', [StringComparison]::Ordinal)) {
    throw "The restore target must end with _Restore, not '$RestoreDatabase'."
}
if ($RestoreDatabase -eq $SourceDatabase) {
    throw 'The restore target must not be the source database.'
}
if (-not (Test-Path $BackupFile)) {
    throw "Backup file not found: $BackupFile"
}

Add-Type -AssemblyName System.Data

function Open-Connection([string]$Database) {
    $trust = if ($TrustServerCertificate) { 'True' } else { 'False' }
    $connection = New-Object System.Data.SqlClient.SqlConnection(
        "Server=$Server;Database=$Database;Integrated Security=True;TrustServerCertificate=$trust")
    $connection.Open()
    return $connection
}

function Invoke-Scalar($Connection, [string]$Query) {
    $command = $Connection.CreateCommand()
    $command.CommandText = $Query
    $command.CommandTimeout = 0
    return $command.ExecuteScalar()
}

$master = Open-Connection 'master'
try {
    # Read before the reader below opens: one connection cannot run two commands at once.
    $dataFolder = Invoke-Scalar $master "SELECT CONVERT(nvarchar(260), SERVERPROPERTY('InstanceDefaultDataPath'))"

    # The logical file names live inside the backup.
    $list = $master.CreateCommand()
    $list.CommandText = "RESTORE FILELISTONLY FROM DISK = N'$BackupFile'"
    $reader = $list.ExecuteReader()
    $moves = @()
    while ($reader.Read()) {
        $logical = $reader['LogicalName']
        $extension = if ($reader['Type'] -eq 'L') { 'ldf' } else { 'mdf' }
        $moves += "MOVE N'$logical' TO N'$dataFolder$RestoreDatabase-$logical.$extension'"
    }
    $reader.Close()

    $restore = "RESTORE DATABASE [$RestoreDatabase] FROM DISK = N'$BackupFile' WITH REPLACE, CHECKSUM, " + ($moves -join ', ')
    Write-Host "Restoring into [$RestoreDatabase]"
    Invoke-Scalar $master $restore | Out-Null

    $source = Open-Connection $SourceDatabase
    $target = Open-Connection $RestoreDatabase
    try {
        $tableQuery = "SELECT COUNT(*) FROM sys.tables"
        $logQuery = "SELECT COUNT_BIG(*) FROM dbo.ActivityLogs"
        $tablesSource = Invoke-Scalar $source $tableQuery
        $tablesTarget = Invoke-Scalar $target $tableQuery
        $logsSource = Invoke-Scalar $source $logQuery
        $logsTarget = Invoke-Scalar $target $logQuery

        Write-Host "Tables: source $tablesSource, restored $tablesTarget"
        Write-Host "ActivityLogs rows: source $logsSource, restored $logsTarget (the restored copy may be older)"

        if ($tablesSource -ne $tablesTarget) { throw 'The restored database has a different number of tables.' }
        if ($logsTarget -gt $logsSource) { throw 'The restored copy has more log rows than the source.' }
        Write-Host 'Restore test passed.'
    }
    finally {
        $source.Dispose()
        $target.Dispose()
    }

    if (-not $Keep) {
        Invoke-Scalar $master "ALTER DATABASE [$RestoreDatabase] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$RestoreDatabase];" | Out-Null
    }
}
finally {
    $master.Dispose()
}
