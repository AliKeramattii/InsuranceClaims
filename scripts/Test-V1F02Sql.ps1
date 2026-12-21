# Run from the repository root in an isolated IC_Developer test session.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$ExpectedSha)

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
foreach ($mode in 'Specialized','Claims','Assessments','Attachments','Portal','FeatureFlags',
    'Browser','BrowserMounted','BrowserAssessments','BrowserAssessmentsMounted') {
    $head = git -c safe.directory=$root rev-parse HEAD
    if ($LASTEXITCODE -or $head -ne $ExpectedSha) { throw 'Candidate SHA mismatch.' }
    $changes = git -c safe.directory=$root status --porcelain --untracked-files=no
    if ($LASTEXITCODE -or $changes) { throw 'Tracked files differ from candidate.' }
    $flags = @(('-' + ($mode -replace 'Mounted$','')))
    if ($mode.EndsWith('Mounted')) { $flags += '-BrowserMount' }
    Write-Host "SQL Server 2019 - $mode HEAD=$head"
    & powershell.exe -NoProfile -File .\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot $dotnetRoot @flags
    if ($LASTEXITCODE) { throw "SQL $mode failed." }
}
Write-Host "Check totals and skipped tests for each suite on $ExpectedSha."
