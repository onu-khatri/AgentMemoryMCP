[CmdletBinding()]
param(
    [Parameter(Mandatory)] [string] $Executable,
    [string] $RepositoryId = 'installer-smoke',
    [ValidateRange(5, 120)] [int] $TimeoutSeconds = 30,
    [string[]] $ExpectedTools = @()
)

$ErrorActionPreference = 'Stop'

$binary = [IO.Path]::GetFullPath($Executable)
if (-not (Test-Path -LiteralPath $binary -PathType Leaf)) {
    throw "Host executable not found: $binary"
}

$root = Join-Path ([IO.Path]::GetTempPath()) ("onu-installer-smoke-" + [Guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $root -Force | Out-Null

$start = [Diagnostics.ProcessStartInfo]::new()
$start.FileName = $binary
$start.WorkingDirectory = Split-Path -Parent $binary
$start.UseShellExecute = $false
$start.CreateNoWindow = $true
$start.RedirectStandardInput = $true
$start.RedirectStandardOutput = $true
$start.RedirectStandardError = $true
$start.Environment['SystemStorage__Root'] = $root
$start.Environment['Repository__Id'] = $RepositoryId
$start.Environment['Embedding__TimeoutSeconds'] = '1'
$start.Environment['OTEL_SDK_DISABLED'] = 'true'
$start.Environment['Observability__ExporterEnabled'] = 'false'

$process = [Diagnostics.Process]::new()
$process.StartInfo = $start

function Send-JsonRpc([int] $Id, [string] $Method, [object] $Parameters) {
    $message = @{ jsonrpc = '2.0'; id = $Id; method = $Method; params = $Parameters }
    $process.StandardInput.WriteLine(($message | ConvertTo-Json -Depth 20 -Compress))
    $process.StandardInput.Flush()
}

function Read-JsonRpc([int] $Id) {
    $deadline = [DateTimeOffset]::UtcNow.AddSeconds($TimeoutSeconds)
    while ([DateTimeOffset]::UtcNow -lt $deadline) {
        $remaining = $deadline - [DateTimeOffset]::UtcNow
        $line = $process.StandardOutput.ReadLineAsync().WaitAsync($remaining).GetAwaiter().GetResult()
        if ($null -eq $line) {
            throw "Host exited before response $Id."
        }
        try {
            $message = $line | ConvertFrom-Json -Depth 30
        } catch {
            throw "Non-JSON content was written to stdout: $line"
        }
        if ($message.jsonrpc -ne '2.0') {
            throw "Invalid JSON-RPC stdout line: $line"
        }
        if ($message.id -eq $Id) {
            return $message
        }
    }
    throw "Timed out waiting for JSON-RPC response $Id."
}

$stderr = $null
try {
    if (-not $process.Start()) {
        throw 'Host process did not start.'
    }
    $stderr = $process.StandardError.ReadToEndAsync()

    Send-JsonRpc 1 'initialize' @{
        protocolVersion = '2025-11-25'
        capabilities = @{}
        clientInfo = @{ name = 'onu-installer-smoke'; version = '1.0' }
    }
    $initialize = Read-JsonRpc 1
    if ($initialize.error) {
        throw "initialize failed: $($initialize | ConvertTo-Json -Depth 10 -Compress)"
    }

    $process.StandardInput.WriteLine((@{
        jsonrpc = '2.0'
        method = 'notifications/initialized'
        params = @{}
    } | ConvertTo-Json -Depth 10 -Compress))
    $process.StandardInput.Flush()

    Send-JsonRpc 2 'tools/list' @{}
    $listed = Read-JsonRpc 2
    if ($listed.error) {
        throw "tools/list failed: $($listed | ConvertTo-Json -Depth 10 -Compress)"
    }

    $names = @($listed.result.tools | ForEach-Object name)
    if ($names.Count -eq 0) {
        throw 'tools/list returned no tools.'
    }
    $missing = @($ExpectedTools | Where-Object { $_ -notin $names })
    if ($missing.Count -gt 0) {
        throw "Host is missing expected tools: $($missing -join ', ')."
    }

    Write-Host "PASS: $binary launched and listed $($names.Count) tools."
    if ($ExpectedTools.Count -gt 0) {
        Write-Host "PASS: expected tools present: $($ExpectedTools -join ', ')."
    }
} finally {
    if ($null -ne $process -and -not $process.HasExited) {
        $process.Kill($true)
    }
    $exitCode = if ($null -ne $process -and $process.HasExited) { $process.ExitCode } else { $null }
    $process.Dispose()
    Remove-Item -LiteralPath $root -Recurse -Force -ErrorAction SilentlyContinue
    if ($null -ne $stderr -and $null -ne $exitCode -and $exitCode -ne 0) {
        Write-Host $stderr.GetAwaiter().GetResult()
    }
}
