$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
Push-Location $repo
try {
    dotnet build PathHistory.slnx -p:RestoreLockedMode=true
    if ($LASTEXITCODE) { throw 'Build failed.' }
    $fixture = (Resolve-Path 'tools/DialogFixture/bin/Debug/net10.0-windows/DialogFixture.exe').Path
    & 'tools/DialogSmoke/bin/Debug/net10.0-windows/DialogSmoke.exe' $fixture
    if ($LASTEXITCODE) { throw 'Windows dialog smoke test failed.' }
} finally { Pop-Location }
