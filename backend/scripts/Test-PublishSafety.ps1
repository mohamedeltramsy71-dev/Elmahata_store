[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot '../src/Elmahata.API'
$project = (Resolve-Path -LiteralPath $project).Path
$output = Join-Path ([IO.Path]::GetTempPath()) ("Elmahata-PublishSafety-" + [Guid]::NewGuid().ToString('N'))
$nested = "wwwroot/publish-safety-" + [Guid]::NewGuid().ToString('N')
$fixtures = @('appsettings.Production.json','appsettings.Local.json','appsettings.Staging.json','secrets.json','.env','.env.example','.envrc','probe.pfx','probe.pem','probe.key','probe.bak',"$nested/secrets.json","$nested/.env","$nested/appsettings.json","$nested/PRIVATE.KEY","$nested/public.txt")
$created = [System.Collections.Generic.List[string]]::new()
$marker = '{"PublishSafetyProbe":"synthetic-fixture-only"}'
$forbidden = '(?i)(?:^|[/\\])(?:\.env(?:\.[^/\\]*)?|\.envrc|secrets\.json|appsettings\.[^/\\]+\.json|[^/\\]+\.(?:pfx|p12|pem|key|ppk|snk|jks|keystore|kdbx|pubxml|publishsettings|bak|mdf|ndf|ldf|log)|\.git|logs)(?:$|[/\\])|[/\\]appsettings\.json$'
try {
    foreach ($relative in $fixtures) {
        $path = Join-Path $project $relative
        if (Test-Path -LiteralPath $path) { throw 'A publish fixture path already exists; use a fresh isolated worktree.' }
    }
    foreach ($relative in $fixtures) {
        $path = Join-Path $project $relative
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $path) | Out-Null
        # CreateNew refuses to overwrite any concurrently created file.
        $stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew)
        $created.Add($path)
        try {
            $bytes = [Text.Encoding]::UTF8.GetBytes($marker)
            $stream.Write($bytes, 0, $bytes.Length)
        } finally { $stream.Dispose() }
    }
    & dotnet publish (Join-Path $project 'Elmahata.API.csproj') -c Release --no-restore -o $output
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    foreach ($required in @('appsettings.json','Elmahata.API.dll',"$nested/public.txt")) {
        if (-not (Test-Path -LiteralPath (Join-Path $output $required) -PathType Leaf)) { throw "Missing required publish output: $required" }
    }
    $bad = @(Get-ChildItem -LiteralPath $output -Recurse -File -Force | Where-Object {
        $_.FullName.Substring($output.Length + 1) -match $forbidden
    })
    if ($bad.Count -gt 0) { throw "Publish contains $($bad.Count) disallowed file(s); investigate only in the isolated output." }
    # Do not scan output contents or print any real config values.
    Write-Host "PUBLISH_SAFETY=PASSED FIXTURES=$($fixtures.Count) FORBIDDEN_FILES=0 OUTPUT=$output"
} finally {
    foreach ($file in $created) {
        if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file -Force }
    }
}
# Clean build outputs that may contain the synthetic fixtures; the normal build
# and test steps then run with the original source files only.
& dotnet clean (Join-Path $project 'Elmahata.API.csproj') -c Release -v quiet
if ($LASTEXITCODE -ne 0) { throw 'Post-probe clean failed.' }
