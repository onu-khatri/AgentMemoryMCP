[CmdletBinding()]
param(
    [string[]] $Hosts = @(),
    [string] $Target = (Join-Path $env:USERPROFILE '.onu'),
    [string] $TgzPath,
    [string] $Version,
    [switch] $SkipBuild,
    [switch] $SkipSmoke,
    [switch] $NoForce
)

$ErrorActionPreference = 'Stop'

$installerRoot = Split-Path -Parent $PSScriptRoot
$buildScript = Join-Path $PSScriptRoot 'build-package.ps1'
$smokeScript = Join-Path $PSScriptRoot 'smoke-host.ps1'

if ([string]::IsNullOrWhiteSpace($TgzPath)) {
    if ($SkipBuild) {
        $dist = Join-Path $installerRoot 'dist'
        $candidate = Get-ChildItem -LiteralPath $dist -Filter 'onu-mcp-hosts-*.tgz' -File -ErrorAction SilentlyContinue |
            Sort-Object LastWriteTime -Descending |
            Select-Object -First 1
        if ($null -eq $candidate) {
            throw "No package found in $dist. Run installer/scripts/build-package.ps1 first."
        }
        $TgzPath = $candidate.FullName
    } else {
        $build = & $buildScript -Version $Version
        $TgzPath = $build.TgzPath
    }
}

$TgzPath = [IO.Path]::GetFullPath($TgzPath)
if (-not (Test-Path -LiteralPath $TgzPath -PathType Leaf)) {
    throw "Package not found: $TgzPath"
}

$targetPath = [IO.Path]::GetFullPath($Target)
Write-Host "Installing $TgzPath"
Write-Host "Target: $targetPath"

$npmArgs = @('exec', '--yes', '--package', $TgzPath, '--', 'onu-mcp-hosts')
if ($Hosts.Count -gt 0) {
    $npmArgs += @('--hosts', ($Hosts -join ','))
} else {
    $npmArgs += '--all'
}
$npmArgs += @('--target', $targetPath, '--no-color')
if (-not $NoForce) {
    $npmArgs += '--force'
}

& npm @npmArgs
if ($LASTEXITCODE -ne 0) {
    throw 'Installer run failed.'
}

$manifest = Join-Path $targetPath 'install-manifest.json'
if (Test-Path -LiteralPath $manifest) {
    Write-Host "Manifest: $manifest"
    Get-Content -LiteralPath $manifest -Raw
}

if (-not $SkipSmoke) {
    $sessionExe = Join-Path $targetPath (Join-Path 'session' 'AgentSession.MCP.SessionHost.exe')
    if (Test-Path -LiteralPath $sessionExe) {
        & $smokeScript -Executable $sessionExe -ExpectedTools @(
            'create_or_activate_session',
            'list_agent_sessions',
            'append_agent_memory',
            'coordinate_agent_task',
            'resume_agent_session',
            'checkpoint_agent_session'
        )
    } else {
        Write-Warning 'Session host is not installed; skipping the smoke test.'
    }
}

Write-Host ''
Write-Host "Help: $(Join-Path $targetPath 'README.md')"
Write-Host "MCP config examples: $(Join-Path $targetPath 'MCP-CLIENT-CONFIG.md')"
