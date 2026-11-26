[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')][string] $Configuration = 'Debug',
    [switch] $SkipInstall,
    [switch] $RunTests
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$previousPath = $env:Path
try {
    $localNode = Join-Path $repo '.tools/node-path.txt'
    if (Test-Path -LiteralPath $localNode) { $env:Path = (Get-Content -LiteralPath $localNode) + ';' + $env:Path }
    if (!(Get-Command npm.cmd -ErrorAction SilentlyContinue)) { throw 'Install Node.js 24 or newer with npm.' }
    Push-Location (Join-Path $repo 'src/PathHistory.UI')
    try {
        if (!$SkipInstall) {
            npm.cmd ci
            if ($LASTEXITCODE) { throw 'npm ci failed.' }
        }
        npm.cmd run build
        if ($LASTEXITCODE) { throw 'The frontend build failed.' }
        if ($RunTests) {
            npm.cmd test
            if ($LASTEXITCODE) { throw 'The frontend tests failed.' }
        }
    } finally { Pop-Location }
    Push-Location $repo
    try {
        dotnet build PathHistory.slnx -c $Configuration -p:RestoreLockedMode=true
        if ($LASTEXITCODE) { throw 'The Windows solution build failed.' }
        $testProject = 'tests/PathHistory.Tests/PathHistory.Tests.csproj'
        if ($RunTests -and (Test-Path -LiteralPath $testProject -PathType Leaf)) {
            dotnet build $testProject -c $Configuration -p:RestoreLockedMode=true
            if ($LASTEXITCODE) { throw 'The .NET test project build failed.' }
            dotnet test --project $testProject -c $Configuration --no-build
            if ($LASTEXITCODE) { throw 'The .NET tests failed.' }
        }
    } finally { Pop-Location }
} finally { $env:Path = $previousPath }
