<#
  Backs up the database, checks the file, copies it to Google Drive with rclone, and deletes the
  old copies. Daily copies are kept 7 days and weekly copies 28 days.

  Schedule it with Task Scheduler on the machine that runs SQL Server:
    daily  : powershell -File backup.ps1 -Kind Daily
    weekly : powershell -File backup.ps1 -Kind Weekly

  Needs sqlcmd and rclone on the PATH, and an rclone remote already configured (rclone config).
  The SQL connection uses Windows authentication unless SQLCMDUSER and SQLCMDPASSWORD are set in
  the environment. No secret is stored in this file.
#>
param(
    [Parameter(Mandatory)][ValidateSet('Daily', 'Weekly')][string]$Kind,
    [string]$Server = '.\SQLEXPRESS',
    [string]$Database = 'Elmahata',
    [Parameter(Mandatory)][string]$BackupFolder,
    [Parameter(Mandatory)][string]$RcloneRemote,   # for example gdrive:ElmahataBackups
    [int]$DailyKeepDays = 7,
    [int]$WeeklyKeepDays = 28,
    [switch]$TrustServerCertificate   # only for a local server with a self-signed certificate
)

$ErrorActionPreference = 'Stop'

function Invoke-Sql([string]$Query) {
    $arguments = @('-S', $Server, '-b', '-Q', $Query)
    if (-not $env:SQLCMDUSER) { $arguments += '-E' }
    if ($TrustServerCertificate) { $arguments += '-C' }
    & sqlcmd @arguments
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed: $Query" }
}

$keepDays = if ($Kind -eq 'Daily') { $DailyKeepDays } else { $WeeklyKeepDays }
$folder = Join-Path $BackupFolder $Kind.ToLowerInvariant()
New-Item -ItemType Directory -Force -Path $folder | Out-Null

$stamp = Get-Date -Format 'yyyyMMdd-HHmmss'
$file = Join-Path $folder "$Database-$Kind-$stamp.bak"

Write-Host "Backing up [$Database] to $file"
Invoke-Sql "BACKUP DATABASE [$Database] TO DISK = N'$file' WITH CHECKSUM, INIT, STATS = 10"
Invoke-Sql "RESTORE VERIFYONLY FROM DISK = N'$file' WITH CHECKSUM"

$remote = "$RcloneRemote/$($Kind.ToLowerInvariant())"
Write-Host "Copying to $remote"
rclone copy $file $remote
if ($LASTEXITCODE -ne 0) { throw 'rclone copy failed. The local copy is kept.' }

# Delete old copies only after the new one is safely on the remote.
Get-ChildItem $folder -Filter '*.bak' |
    Where-Object { $_.LastWriteTime -lt (Get-Date).AddDays(-$keepDays) } |
    Remove-Item -Force

rclone delete $remote --min-age "${keepDays}d"
if ($LASTEXITCODE -ne 0) { throw 'rclone delete of old copies failed.' }

Write-Host "Done: $file"
