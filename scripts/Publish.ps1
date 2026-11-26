[CmdletBinding()]
param(
    [ValidateSet('win-x64', 'win-arm64')][string] $Runtime = 'win-x64',
    [switch] $SkipInstall,
    [string] $MakeNsis,
    [string] $Bootstrapper
)
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$installerScript = Join-Path $repo 'installer/PathHistory.nsi'
$hasInstaller = Test-Path -LiteralPath $installerScript -PathType Leaf
if (!$hasInstaller -and ($MakeNsis -or $Bootstrapper)) {
    throw 'Installer packaging requires a local installer/PathHistory.nsi.'
}
& "$PSScriptRoot/Build.ps1" -Configuration Release -SkipInstall:$SkipInstall -RunTests
Push-Location $repo
try {
    $project = [xml](Get-Content -Raw -LiteralPath 'src/PathHistory.Desktop/PathHistory.Desktop.csproj')
    $version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
    if ($version -notmatch '^\d+\.\d+\.\d+$') { throw 'The package version must have three numeric components.' }
    $artifacts = Join-Path $repo 'artifacts'
    New-Item -ItemType Directory -Force -Path $artifacts | Out-Null
    $target = Join-Path $artifacts "PathHistory-$Runtime"
    $staging = Join-Path $artifacts ('publish-' + [Guid]::NewGuid().ToString('N'))
    dotnet publish src/PathHistory.Desktop -c Release -r $Runtime --self-contained -o $staging -p:RestoreLockedMode=true
    if ($LASTEXITCODE) { throw 'Publishing failed.' }
    if (Test-Path -LiteralPath $target) {
        $resolved = (Resolve-Path -LiteralPath $target).Path
        if ($resolved -ne $target -or (Get-Item -LiteralPath $resolved).Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw 'The publish destination was redirected.'
        }
        Remove-Item -LiteralPath $resolved -Recurse -Force
    }
    Move-Item -LiteralPath $staging -Destination $target
    $zip = Join-Path $artifacts "PathHistory-$version-$Runtime.zip"
    Compress-Archive -Path "$target/*" -DestinationPath $zip -Force

    if (!$hasInstaller) { return }
    if (!$MakeNsis) {
        $installed = Get-Command makensis.exe -ErrorAction SilentlyContinue
        if ($installed) { $MakeNsis = $installed.Source }
    }
    if (!$MakeNsis) { return }
    if (!$Bootstrapper) { throw 'Provide the official Microsoft Evergreen WebView2 Bootstrapper with -Bootstrapper.' }
    $bootstrapperPath = (Resolve-Path -LiteralPath $Bootstrapper).Path
    $signature = Get-AuthenticodeSignature -LiteralPath $bootstrapperPath
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notlike '*O=Microsoft Corporation*') {
        throw 'The WebView2 bootstrapper must have a valid Microsoft signature.'
    }
    $deleteCommands = [Collections.Generic.List[string]]::new()
    $deleteCommands.Add('!macro RemovePublishedFiles')
    Get-ChildItem -LiteralPath $target -File -Recurse | ForEach-Object {
        $deleteCommands.Add(('  Delete "$INSTDIR\{0}"' -f $_.FullName.Substring($target.Length + 1)))
    }
    Get-ChildItem -LiteralPath $target -Directory -Recurse | Sort-Object { $_.FullName.Length } -Descending | ForEach-Object {
        $deleteCommands.Add(('  RMDir "$INSTDIR\{0}"' -f $_.FullName.Substring($target.Length + 1)))
    }
    $deleteCommands.Add('!macroend')
    $deleteList = Join-Path $artifacts "Uninstall-$Runtime.nsh"
    [IO.File]::WriteAllLines($deleteList, $deleteCommands)
    $installer = Join-Path $artifacts "PathHistory-Setup-$version-$Runtime.exe"
    & $MakeNsis '/V2' "/DPublishDir=$target" "/DSetupPath=$installer" "/DDeleteList=$deleteList" "/DBootstrapper=$bootstrapperPath" "/DRuntime=$Runtime" "/DVersion=$version" $installerScript
    if ($LASTEXITCODE) { throw 'Installer compilation failed.' }
    Get-FileHash -Algorithm SHA256 -LiteralPath $installer, $zip | ForEach-Object {
        '{0}  {1}' -f $_.Hash.ToLowerInvariant(), [IO.Path]::GetFileName($_.Path)
    } | Set-Content -LiteralPath (Join-Path $artifacts "SHA256-$version-$Runtime.txt") -Encoding ASCII
} finally { Pop-Location }
