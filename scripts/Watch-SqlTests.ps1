# Watches for a request flag and runs the SQL integration tests when it appears.
# Must be started from an IC_Developer terminal. It runs exactly one command:
# scripts\Test-SqlIntegration.ps1 against local SQLEXPRESS / InsuranceClaims_Test.
# Start it on an owner-reviewed checkout reserved for verification. The flag is never read.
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
if ($account -ne "$env:COMPUTERNAME\IC_Developer") {
    Write-Host "Refused: run this from an IC_Developer terminal (current account: $account)."
    exit 2
}

$repo = Split-Path $PSScriptRoot -Parent
$server = 'lpc:localhost\SQLEXPRESS'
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

function Get-TestSnapshot {
    $files = @(git -C $repo -c "safe.directory=$repo" -c core.quotepath=false ls-files `
        --cached --others --exclude-standard -- src tests scripts InsuranceClaims.slnx global.json NuGet.Config)
    if ($LASTEXITCODE -ne 0 -or $files.Count -eq 0) { throw 'Cannot identify the test checkout.' }

    $manifest = foreach ($file in $files | Sort-Object -Unique) {
        $path = Join-Path $repo $file
        if (Test-Path -LiteralPath $path -PathType Leaf) {
            "$file $((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash)"
        }
        else { "$file missing" }
    }
    $hash = [Security.Cryptography.SHA256]::Create()
    try { [BitConverter]::ToString($hash.ComputeHash([Text.Encoding]::UTF8.GetBytes($manifest -join "`n"))).Replace('-', '') }
    finally { $hash.Dispose() }
}

$snapshot = Get-TestSnapshot
$head = git -C $repo -c "safe.directory=$repo" rev-parse HEAD
if ($LASTEXITCODE -ne 0) { throw 'Cannot identify the base commit.' }

Write-Host "Watching $dir for $server / InsuranceClaims_Test, base=$head snapshot=$snapshot."
Write-Host 'Keep this checkout unchanged. Stop with stop.flag or Ctrl+C.'
while ($true) {
    Set-Content -LiteralPath $alive -Value "alive $(Get-Stamp) account=$account snapshot=$snapshot" -Encoding utf8

    if (Test-Path $stop) {
        Write-Host 'stop.flag found. Exiting.'
        Set-Content -Path $alive -Value "stopped $(Get-Stamp)" -Encoding utf8
        break
    }

    if (Test-Path $request) {
        Remove-Item $request -Force
        Remove-Item $done -ErrorAction SilentlyContinue
        Write-Host "[$(Get-Stamp)] request received, running SQL tests..."

        $exit = 2
        if ((Get-TestSnapshot) -ne $snapshot) {
            $output = 'Test sources changed after startup. Review the checkout and restart the watcher.'
        }
        else {
            $child = New-Object System.Diagnostics.ProcessStartInfo
            $child.FileName = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
            $child.Arguments = "-NoProfile -File `"$runner`" -Server $server -DotnetRoot `"$DotnetRoot`""
            $child.UseShellExecute = $false
            $child.CreateNoWindow = $true
            $child.RedirectStandardOutput = $true
            $child.RedirectStandardError = $true
            try {
                $process = [Diagnostics.Process]::Start($child)
                try {
                    $standard = $process.StandardOutput.ReadToEndAsync()
                    $errors = $process.StandardError.ReadToEndAsync()
                    $process.WaitForExit()
                    $output = @($standard.Result, $errors.Result)
                    $exit = $process.ExitCode
                }
                finally { $process.Dispose() }
            }
            catch { $output = "Could not run the test command. $($_.Exception.Message)" }
            if ((Get-TestSnapshot) -ne $snapshot) {
                $output = 'Test sources changed during the run. The test result is invalid.'
                $exit = 2
            }
        }
        Set-Content -LiteralPath $result -Value $output -Encoding utf8

        $text = $output -join "`n"
        $total = if ($text -match 'total:\s*(\d+)') { $Matches[1] } else { '?' }
        $failed = if ($text -match 'failed:\s*(\d+)') { $Matches[1] } else { '?' }
        $skipped = if ($text -match 'skipped:\s*(\d+)') { $Matches[1] } else { '?' }
        $passed = if ($text -match '(?:succeeded|passed):\s*(\d+)') { $Matches[1] } else { '?' }
        $line = "total=$total passed=$passed failed=$failed skipped=$skipped exit=$exit base=$head snapshot=$snapshot at=$(Get-Stamp)"
        Set-Content -LiteralPath $done -Value $line -Encoding utf8
        Write-Host "[$(Get-Stamp)] finished: $line"
    }

    Start-Sleep -Seconds 5
}
