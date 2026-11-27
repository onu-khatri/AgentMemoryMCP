[CmdletBinding()]
param(
    [string] $Configuration = 'Release',
    [ValidateSet('win-x64')] [string] $Runtime = 'win-x64',
    [string] $Version,
    [string] $OutputDir,
    [switch] $SkipPublish,
    [switch] $KeepPdb
)

$ErrorActionPreference = 'Stop'

$installerRoot = Split-Path -Parent $PSScriptRoot
$repoRoot = Split-Path -Parent $installerRoot
if ([string]::IsNullOrWhiteSpace($OutputDir)) {
    $OutputDir = Join-Path $installerRoot 'dist'
}
$buildRoot = Join-Path $installerRoot 'build'
$publishRoot = Join-Path $buildRoot 'hosts'
$stagingRoot = Join-Path $buildRoot 'package'

$hosts = Get-Content -LiteralPath (Join-Path $installerRoot 'hosts.json') -Raw | ConvertFrom-Json
$package = Get-Content -LiteralPath (Join-Path $installerRoot 'package.json') -Raw | ConvertFrom-Json
$effectiveVersion = if ([string]::IsNullOrWhiteSpace($Version)) { $package.version } else { $Version.Trim() }
if ($effectiveVersion -notmatch '^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$') {
    throw "Invalid version '$effectiveVersion'. Use a semver value such as 1.2.3."
}

Write-Host "onu-mcp-hosts package $effectiveVersion ($Runtime)"

if (-not $SkipPublish) {
    if (Test-Path -LiteralPath $publishRoot) {
        Remove-Item -LiteralPath $publishRoot -Recurse -Force
    }
    foreach ($hostEntry in $hosts) {
        $project = Join-Path $repoRoot $hostEntry.project
        $destination = Join-Path $publishRoot $hostEntry.id
        Write-Host "publish $($hostEntry.id)"
        & dotnet publish $project -c $Configuration -r $Runtime --self-contained false `
            -p:PublishSingleFile=false -p:DebugType=None -p:GenerateDocumentationFile=false `
            -o $destination --nologo
        if ($LASTEXITCODE -ne 0) {
            throw "dotnet publish failed for $($hostEntry.id)."
        }
    }
}

if (Test-Path -LiteralPath $stagingRoot) {
    Remove-Item -LiteralPath $stagingRoot -Recurse -Force
}
New-Item -ItemType Directory -Path (Join-Path $stagingRoot 'hosts') -Force | Out-Null

foreach ($hostEntry in $hosts) {
    $source = Join-Path $publishRoot $hostEntry.id
    if (-not (Test-Path -LiteralPath $source)) {
        throw "Published files for '$($hostEntry.id)' are missing. Run without -SkipPublish first."
    }

    $destination = Join-Path $stagingRoot (Join-Path 'hosts' $hostEntry.id)
    Copy-Item -LiteralPath $source -Destination $destination -Recurse -Force

    $base = [IO.Path]::GetFileNameWithoutExtension($hostEntry.entryAssembly)
    $required = @($hostEntry.executable, $hostEntry.entryAssembly, "$base.runtimeconfig.json", "$base.deps.json")
    $missing = @($required | Where-Object { -not (Test-Path -LiteralPath (Join-Path $destination $_)) })
    if ($missing.Count -gt 0) {
        throw "Published files for '$($hostEntry.id)' are incomplete: $($missing -join ', ')."
    }

    $drop = @(Get-ChildItem -LiteralPath $destination -Recurse -File | Where-Object {
        $_.Extension -eq '.xml' -or (-not $KeepPdb -and $_.Extension -eq '.pdb')
    })
    if ($drop.Count -gt 0) {
        $drop | Remove-Item -Force
    }
}

Copy-Item -LiteralPath (Join-Path $installerRoot 'bin') -Destination (Join-Path $stagingRoot 'bin') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $installerRoot 'lib') -Destination (Join-Path $stagingRoot 'lib') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $installerRoot 'docs') -Destination (Join-Path $stagingRoot 'docs') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $installerRoot 'hosts.json') -Destination (Join-Path $stagingRoot 'hosts.json') -Force
Copy-Item -LiteralPath (Join-Path $installerRoot 'README.md') -Destination (Join-Path $stagingRoot 'README.md') -Force

$stagedPackage = Get-Content -LiteralPath (Join-Path $installerRoot 'package.json') -Raw | ConvertFrom-Json
$stagedPackage.version = $effectiveVersion
$stagedPackage | ConvertTo-Json -Depth 20 | Set-Content -LiteralPath (Join-Path $stagingRoot 'package.json') -Encoding utf8

New-Item -ItemType Directory -Path $OutputDir -Force | Out-Null
Write-Host "npm pack $stagingRoot"
$packJson = & npm pack $stagingRoot --pack-destination $OutputDir --json
if ($LASTEXITCODE -ne 0) {
    throw 'npm pack failed.'
}
$packInfo = ($packJson -join "`n") | ConvertFrom-Json
$tgzName = @($packInfo)[0].filename
$tgzPath = Join-Path $OutputDir $tgzName
if (-not (Test-Path -LiteralPath $tgzPath)) {
    throw "npm pack did not create $tgzPath."
}

$hash = (Get-FileHash -LiteralPath $tgzPath -Algorithm SHA256).Hash.ToLowerInvariant()
$hashPath = "$tgzPath.sha256"
Set-Content -LiteralPath $hashPath -Value "$hash  $tgzName" -NoNewline -Encoding ascii
$sizeMb = [math]::Round((Get-Item -LiteralPath $tgzPath).Length / 1MB, 1)

Write-Host ''
Write-Host "Package: $tgzPath"
Write-Host "Size:    $sizeMb MB"
Write-Host "SHA256:  $hash"
Write-Host ''
Write-Host 'Host payloads:'
foreach ($hostEntry in $hosts) {
    $folder = Join-Path $stagingRoot (Join-Path 'hosts' $hostEntry.id)
    $hostSize = [math]::Round(((Get-ChildItem -LiteralPath $folder -Recurse -File | Measure-Object Length -Sum).Sum / 1MB), 1)
    Write-Host ("  {0,-24} {1,7} MB" -f $hostEntry.id, $hostSize)
}

[pscustomobject]@{
    TgzPath = $tgzPath
    HashPath = $hashPath
    Sha256 = $hash
    Version = $effectiveVersion
    SizeMB = $sizeMb
}
