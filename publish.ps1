# Builds a self-contained win-x64 release with bundled libmpv and zips it into dist/.
# Usage: .\publish.ps1
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot

& (Join-Path $root 'tools\Verify-LibMpv.ps1')

$sharedRoot = Join-Path $root 'shared'
if (-not (Test-Path -LiteralPath (Join-Path $sharedRoot 'src\LightWeaver.Core\LightWeaver.Core.csproj'))) {
    throw 'The LightWeaver-Core source is missing from shared\. Where shared is a submodule, run git submodule update --init.'
}
# Where shared is a submodule, the checked-out Core must be the committed pin, clean. A public
# snapshot or a source archive carries Core's files directly and has no pin to check.
$sharedEntry = $null
$sourceCommit = $null
if (Test-Path -LiteralPath (Join-Path $root '.git')) {
    $sharedEntry = git -C $root ls-tree HEAD shared
    if ($LASTEXITCODE -ne 0 -or $sharedEntry -notmatch '^(160000 commit|040000 tree) [0-9a-f]{40}\tshared$') {
        throw 'git cannot read shared at HEAD in this checkout, so the Core source cannot be checked.'
    }
    $changes = git -C $root status --porcelain --untracked-files=normal --ignore-submodules=all
    if ($LASTEXITCODE -ne 0 -or $changes) {
        throw 'The checkout must be clean before publishing, so the package is built from the committed source.'
    }
    $sourceCommit = git -C $root rev-parse --verify 'HEAD^{commit}'
}
if ($sharedEntry -match '^160000 commit ([0-9a-f]{40})\tshared$') {
    $pinnedCore = $Matches[1]
    $stagedCore = git -C $root rev-parse --verify :shared
    if ($LASTEXITCODE -ne 0 -or $stagedCore -ne $pinnedCore) {
        throw 'The staged LightWeaver-Core pin differs from HEAD. Commit or unstage the pin before publishing.'
    }
    $checkedOutCore = git -C $sharedRoot rev-parse --verify HEAD
    if ($LASTEXITCODE -ne 0 -or $checkedOutCore -ne $pinnedCore) {
        throw 'The checked-out LightWeaver-Core commit differs from HEAD. Run git submodule update --init before publishing.'
    }
    $coreChanges = git -C $sharedRoot status --porcelain --untracked-files=normal
    if ($LASTEXITCODE -ne 0 -or $coreChanges) {
        throw 'The LightWeaver-Core checkout must be clean before publishing.'
    }
}

$props = Join-Path $root 'Directory.Build.props'
$version = (Select-String -Path $props -Pattern '<Version>([^<]+)</Version>').Matches[0].Groups[1].Value
if (-not $version) { Write-Error 'No <Version> found in Directory.Build.props' }
$csproj = Join-Path $root 'src\LightWeaver.WinUI\LightWeaver.WinUI.csproj'

$publishDir = Join-Path $root 'dist\publish'
if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
$sourceRecord = Join-Path $root "dist\LightWeaver-$version-source.txt"
Remove-Item -LiteralPath $sourceRecord -Force -ErrorAction SilentlyContinue

Write-Host "Publishing LightWeaver $version (self-contained win-x64)..."
Push-Location -LiteralPath $root
try {
    dotnet publish $csproj -c Release -r win-x64 --self-contained true -o $publishDir
    if ($LASTEXITCODE -ne 0) { Write-Error 'dotnet publish failed' }
} finally {
    Pop-Location
}

if (-not (Test-Path (Join-Path $publishDir 'libmpv-2.dll'))) {
    Write-Error 'libmpv-2.dll did not land in the publish output'
}
& (Join-Path $root 'tools\Verify-LibMpv.ps1') -LibraryPath (Join-Path $publishDir 'libmpv-2.dll')

# Sign BEFORE the zip and before installer.ps1 compiles this directory, so the portable zip and the
# installed copy carry the same signature. Signing after either one would leave an unsigned exe
# inside a signed installer, which is the arrangement that looks fine and helps nobody.
#
# Only our own binaries: the apphost the user launches, the managed assembly behind it, and the
# libraries it is built on. The updater compares an installer's signer with this exe's. The .NET
# and Windows App SDK runtime files are already signed by Microsoft, and re-signing a third party's
# libmpv-2.dll with our certificate would assert authorship we do not have.
& (Join-Path $root 'sign.ps1') -Path @(
    (Join-Path $publishDir 'LightWeaver.exe'),
    (Join-Path $publishDir 'LightWeaver.dll'),
    (Join-Path $publishDir 'LightWeaver.Windows.dll'),
    (Join-Path $publishDir 'LightWeaver.Core.dll'),
    (Join-Path $publishDir 'LightWeaver.Localization.dll')
)

$zip = Join-Path $root "dist\LightWeaver-$version-win-x64.zip"
if (Test-Path $zip) { Remove-Item $zip -Force }
Compress-Archive -Path (Join-Path $publishDir '*') -DestinationPath $zip

if ($sourceCommit) { Set-Content -LiteralPath $sourceRecord -Value "commit $sourceCommit" -Encoding ascii }

Write-Host "Done: $zip"
Get-Item $zip | Select-Object Name, @{n='SizeMB';e={[math]::Round($_.Length/1MB,1)}}
