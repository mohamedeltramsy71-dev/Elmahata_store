<#
  Builds efbundle.exe: one file that applies every migration to a database, with no SDK needed
  on the server. Run it from anywhere, on the machine that has the .NET SDK and dotnet-ef.

  Apply it with the account that owns the schema (not the runtime account):
    $env:MIGRATION_CONNECTION = '<connection string>'
    .\efbundle.exe --connection $env:MIGRATION_CONNECTION

  The connection string is never written to a file by this script.
  Needs dotnet-ef installed (dotnet tool install --global dotnet-ef --version 8.0.34).
#>
param(
    [string]$Runtime = 'win-x64',
    [string]$Output = (Join-Path $PSScriptRoot 'artifacts\efbundle.exe')
)

$ErrorActionPreference = 'Stop'

$backend = Resolve-Path (Join-Path $PSScriptRoot '..\..\backend')
$outputFolder = Split-Path $Output -Parent
New-Item -ItemType Directory -Force -Path $outputFolder | Out-Null

Push-Location $backend
try {
    dotnet ef migrations bundle `
        --project src\Elmahata.Infrastructure `
        --startup-project src\Elmahata.API `
        --self-contained `
        --target-runtime $Runtime `
        --output $Output `
        --force

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet ef migrations bundle failed with exit code $LASTEXITCODE."
    }
}
finally {
    Pop-Location
}

Write-Host "Bundle ready: $Output"
Write-Host 'Apply it: .\efbundle.exe --connection $env:MIGRATION_CONNECTION'
