# Packaging verification only: no DLL is loaded and no Windows UI is opened.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$verify = Join-Path $root 'tools\Verify-LibMpv.ps1'
$library = Join-Path $root 'native\win-x64\libmpv-2.dll'
$manifestPath = Join-Path $root 'dependencies\libmpv.json'
$fixture = Join-Path ([IO.Path]::GetTempPath()) ('lw-libmpv-verifier-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $fixture | Out-Null
$checks = 0

function Assert-Rejected {
    param([scriptblock]$Action, [string]$ExpectedMessage)
    try {
        & $Action
    } catch {
        if ($_.Exception.Message -like "*$ExpectedMessage*") {
            Write-Host "PASS: rejects $ExpectedMessage"
            return
        }
        throw
    }
    throw "Expected verifier to reject $ExpectedMessage."
}

function Invoke-FixtureGit([string]$Repository, [string[]]$Arguments) {
    $result = & git -C $Repository -c user.name=Fixture -c user.email=fixture@example.invalid @Arguments
    if ($LASTEXITCODE -ne 0) { throw "Git fixture command failed: $($Arguments[0])" }
    return $result
}

try {
    & $verify -LibraryPath $library -ManifestPath $manifestPath
    Write-Host 'PASS: accepts the recorded library'
    $checks++

    Assert-Rejected { & $verify -LibraryPath (Join-Path $fixture 'missing.dll') } 'libmpv-2.dll is missing'
    $checks++

    $wrongLibrary = Join-Path $fixture 'wrong.dll'
    [IO.File]::WriteAllBytes($wrongLibrary, [byte[]]@(0, 1, 2, 3))
    Assert-Rejected { & $verify -LibraryPath $wrongLibrary } 'SHA-256 does not match'
    $checks++

    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $wrongManifest = Join-Path $fixture 'manifest.json'
    $manifest.version = 'wrong-version'
    [IO.File]::WriteAllText($wrongManifest, ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    Assert-Rejected { & $verify -LibraryPath $library -ManifestPath $wrongManifest } 'file version does not match'
    $checks++

    $manifest.sha256 = 'not-a-sha256'
    [IO.File]::WriteAllText($wrongManifest, ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    Assert-Rejected { & $verify -LibraryPath $library -ManifestPath $wrongManifest } 'Invalid libmpv manifest'
    $checks++

    $manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
    $manifest.version = ''
    [IO.File]::WriteAllText($wrongManifest, ($manifest | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    Assert-Rejected { & $verify -LibraryPath $library -ManifestPath $wrongManifest } 'Invalid libmpv manifest'
    $checks++

    # Publishing must fail before deleting an existing output or starting dotnet/signing.
    $publishFixture = Join-Path $fixture 'publisher'
    $fixtureTools = Join-Path $publishFixture 'tools'
    $fixtureOutput = Join-Path $publishFixture 'dist\publish'
    New-Item -ItemType Directory -Path $fixtureTools, $fixtureOutput | Out-Null
    Copy-Item -LiteralPath (Join-Path $root 'publish.ps1') -Destination $publishFixture
    Copy-Item -LiteralPath $verify -Destination $fixtureTools
    $sentinel = Join-Path $fixtureOutput 'keep.txt'
    [IO.File]::WriteAllText($sentinel, 'existing output')
    Assert-Rejected { & (Join-Path $publishFixture 'publish.ps1') } 'libmpv-2.dll is missing'
    $checks++

    $fixtureNative = Join-Path $publishFixture 'native\win-x64'
    $fixtureDependencies = Join-Path $publishFixture 'dependencies'
    $fixtureCore = Join-Path $publishFixture 'shared'
    $fixtureProject = Join-Path $fixtureCore 'src\LightWeaver.Core\LightWeaver.Core.csproj'
    New-Item -ItemType Directory -Path $fixtureNative, $fixtureDependencies, (Split-Path $fixtureProject -Parent) -Force | Out-Null
    Copy-Item -LiteralPath $library -Destination $fixtureNative
    Copy-Item -LiteralPath $manifestPath -Destination $fixtureDependencies
    [IO.File]::WriteAllText($fixtureProject, '<Project />')
    Invoke-FixtureGit $fixtureCore @('init', '-q')
    Invoke-FixtureGit $fixtureCore @('add', '--', 'src')
    Invoke-FixtureGit $fixtureCore @('commit', '-qm', 'Pinned fixture')
    $pin = Invoke-FixtureGit $fixtureCore @('rev-parse', 'HEAD')
    Invoke-FixtureGit $publishFixture @('init', '-q')
    [IO.File]::WriteAllText((Join-Path $publishFixture '.gitignore'), "/native/`r`n/dist/`r`n")
    Invoke-FixtureGit $publishFixture @('add', '--', '.gitignore', 'publish.ps1', 'tools', 'dependencies')
    Invoke-FixtureGit $publishFixture @('update-index', '--add', '--cacheinfo', "160000,$pin,shared")
    Invoke-FixtureGit $publishFixture @('commit', '-qm', 'Record fixture pin')

    $stray = Join-Path $publishFixture 'stray.txt'
    [IO.File]::WriteAllText($stray, 'not committed')
    Assert-Rejected { & (Join-Path $publishFixture 'publish.ps1') } 'checkout must be clean before publishing'
    $checks++
    Remove-Item -LiteralPath $stray

    [IO.File]::WriteAllText($fixtureProject, '<Project Sdk="Microsoft.NET.Sdk" />')
    Assert-Rejected { & (Join-Path $publishFixture 'publish.ps1') } 'LightWeaver-Core checkout must be clean'
    $checks++
    Invoke-FixtureGit $fixtureCore @('commit', '-qam', 'Different fixture commit')
    $other = Invoke-FixtureGit $fixtureCore @('rev-parse', 'HEAD')
    Assert-Rejected { & (Join-Path $publishFixture 'publish.ps1') } 'checked-out LightWeaver-Core commit differs from HEAD'
    $checks++
    Invoke-FixtureGit $publishFixture @('update-index', '--cacheinfo', "160000,$other,shared")
    Assert-Rejected { & (Join-Path $publishFixture 'publish.ps1') } 'staged LightWeaver-Core pin differs from HEAD'
    $checks++

    if (-not (Test-Path -LiteralPath $sentinel)) { throw 'Publishing deleted its output before verification.' }
    Write-Host 'PASS: rejected publish preserves existing output'
    $checks++

    Write-Host "RESULT: PASS ($checks libmpv verification checks)"
} finally {
    $resolvedFixture = [IO.Path]::GetFullPath($fixture)
    $temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
    if (-not $resolvedFixture.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'Fixture cleanup escaped the temporary directory.'
    }
    Remove-Item -LiteralPath $resolvedFixture -Recurse -Force
}
