# Watches for a request flag and runs the SQL integration tests when it appears.
# Must be started from an IC_Developer terminal. It runs exactly one command:
# scripts\Test-SqlIntegration.ps1. It takes no parameter that executes anything.
#
# Files (all inside .overnight/, which is git-ignored):
#   sql-request.flag   created by the requester; deleted by this watcher before each run
#   sql-result.txt     full output of the last run
#   sql-result.done    one-line summary of the last run (total/failed/skipped, timestamp)
#   watcher-alive.txt  written on start and refreshed on every poll
#   stop.flag          makes the watcher exit
[CmdletBinding()]
param(
    # Folder of a .NET SDK that is not on PATH, for example E:\dotnet403
    [ValidatePattern('^[A-Za-z]:\\[A-Za-z0-9_\\ .-]+$')]
    [string]$DotnetRoot = 'E:\dotnet403'
)

$ErrorActionPreference = 'Stop'

$account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
if ($account.Split('\')[-1] -ne 'IC_Developer') {
    Write-Host "Refused: run this from an IC_Developer terminal (current account: $account)."
    exit 2
}

$repo = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $repo '.overnight'
New-Item -ItemType Directory -Force -Path $dir | Out-Null

$request = Join-Path $dir 'sql-request.flag'
$stop = Join-Path $dir 'stop.flag'
$alive = Join-Path $dir 'watcher-alive.txt'
$result = Join-Path $dir 'sql-result.txt'
$done = Join-Path $dir 'sql-result.done'
$runner = Join-Path $PSScriptRoot 'Test-SqlIntegration.ps1'

# A stale stop flag from an earlier night must not end this run immediately.
Remove-Item $stop -ErrorAction SilentlyContinue

function Get-Stamp { (Get-Date).ToString('yyyy-MM-dd HH:mm:ss') }

Write-Host "Watching $dir (stop by creating stop.flag or pressing Ctrl+C)."
while ($true) {
    Set-Content -Path $alive -Value "alive $(Get-Stamp) account=$account" -Encoding utf8

    if (Test-Path $stop) {
        Write-Host 'stop.flag found. Exiting.'
        Set-Content -Path $alive -Value "stopped $(Get-Stamp)" -Encoding utf8
        break
    }

    if (Test-Path $request) {
        Remove-Item $request -Force
        Remove-Item $done -ErrorAction SilentlyContinue
        Write-Host "[$(Get-Stamp)] request received, running SQL tests..."

        $output = & powershell -NoProfile -ExecutionPolicy Bypass -File $runner -DotnetRoot $DotnetRoot 2>&1 |
            ForEach-Object { "$_" }
        $exit = $LASTEXITCODE
        Set-Content -Path $result -Value $output -Encoding utf8

        $text = $output -join "`n"
        $total = if ($text -match 'total:\s*(\d+)') { $Matches[1] } else { '?' }
        $failed = if ($text -match 'failed:\s*(\d+)') { $Matches[1] } else { '?' }
        $skipped = if ($text -match 'skipped:\s*(\d+)') { $Matches[1] } else { '?' }
        $line = "total=$total failed=$failed skipped=$skipped exit=$exit at=$(Get-Stamp)"
        Set-Content -Path $done -Value $line -Encoding utf8
        Write-Host "[$(Get-Stamp)] finished: $line"
    }

    Start-Sleep -Seconds 5
}
