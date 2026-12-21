# Run from the repository root in an isolated IC_Developer test session.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$ExpectedSha,
    [switch]$BrowserOnly
)

$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'IC_Developer' -or $env:IC_TEST_SQL) {
    throw 'Use a fresh IC_Developer terminal without IC_TEST_SQL.'
}
$root = (Get-Location).Path.Replace('\','/')
if ($root -ne 'C:/Projects/InsuranceClaims') { throw 'Unexpected working directory.' }
$branch = 'dev/atefeh-backend-continuation'
$current = git -c safe.directory=$root branch --show-current
if ($LASTEXITCODE -or $current -ne $branch) { throw 'Wrong branch.' }
$remote = git -c safe.directory=$root ls-remote --exit-code origin "refs/heads/$branch"
if ($LASTEXITCODE -or ($remote -split '\s+')[0] -ne $ExpectedSha) { throw 'Remote SHA mismatch.' }
$env:IC_TEST_CHROME = Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'
if (!(Test-Path -LiteralPath $env:IC_TEST_CHROME)) { throw 'Chrome is required.' }
$dotnetRoot = 'C:\Program Files\dotnet'
$journeys = @('Browser','BrowserMounted','BrowserAssessments','BrowserAssessmentsMounted')
$modes = if ($BrowserOnly) { $journeys } else {
    @('Specialized','Claims','Assessments','Attachments','Portal','FeatureFlags') + $journeys
}
$failed = @()
foreach ($mode in $modes) {
    $head = git -c safe.directory=$root rev-parse HEAD
    if ($LASTEXITCODE -or $head -ne $ExpectedSha) { throw 'Candidate SHA mismatch.' }
    $changes = git -c safe.directory=$root status --porcelain --untracked-files=no
    if ($LASTEXITCODE -or $changes) { throw 'Tracked files differ from candidate.' }
    $flags = @(('-' + ($mode -replace 'Mounted$','')))
    if ($mode.EndsWith('Mounted')) { $flags += '-BrowserMount' }
    Write-Host "SQL Server 2019 - $mode HEAD=$head"
    $previousDiagnostics = $env:IC_BROWSER_TLS_DIAGNOSTICS
    try {
        if ($BrowserOnly) { $env:IC_BROWSER_TLS_DIAGNOSTICS = '1' }
        & powershell.exe -NoProfile -File .\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot $dotnetRoot @flags
        $result = $LASTEXITCODE
    }
    finally {
        $env:IC_BROWSER_TLS_DIAGNOSTICS = $previousDiagnostics
    }
    if ($result) {
        if (!$BrowserOnly) { throw "SQL $mode failed." }
        # Keep each distinct journey's result. Never retry a failed stage.
        Write-Warning "SQL $mode failed (exit $result)."
        $failed += $mode
    }
}
if ($failed.Count) { throw "Failed browser stages on $ExpectedSha - $($failed -join ', ')" }
Write-Host "Check totals and skipped tests for each suite on $ExpectedSha."
