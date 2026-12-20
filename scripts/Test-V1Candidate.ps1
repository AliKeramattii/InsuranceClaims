# Run from the repository root in an isolated IC_Developer test session.
[CmdletBinding()]
param([Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$ExpectedSha)

$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'IC_Developer' -or $env:IC_TEST_SQL) {
    throw 'Use a fresh IC_Developer terminal without IC_TEST_SQL.'
}
$root = (Get-Location).Path.Replace('\','/')
if ($root -ne 'C:/Projects/InsuranceClaims') { throw 'Unexpected working directory.' }
$head = git -c safe.directory=$root rev-parse HEAD
if ($LASTEXITCODE -or $head -ne $ExpectedSha) { throw 'Candidate SHA mismatch.' }
$changes = git -c safe.directory=$root status --porcelain --untracked-files=no
if ($LASTEXITCODE -or $changes) { throw 'Tracked files differ from candidate.' }
$remote = git -c safe.directory=$root ls-remote --exit-code origin refs/heads/dev/atefeh-backend-continuation
if ($LASTEXITCODE -or ($remote -split '\s+')[0] -ne $ExpectedSha) { throw 'Remote SHA mismatch.' }
Write-Host "Testing $head"
$dotnetRoot = 'C:\Program Files\dotnet'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'
$env:IC_TEST_CHROME = Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'
if (!(Test-Path -LiteralPath $env:IC_TEST_CHROME)) { throw 'Chrome is required.' }
foreach ($key in 'IC_FE','IC_FE04','IC_FE05','IC_FE06','IC_FE07') {
    [Environment]::SetEnvironmentVariable(($key+'_SCREENSHOTS'),(Join-Path $root "artifacts/fe-08/$head/$key"))
}
& $dotnet restore InsuranceClaims.slnx --locked-mode --force --no-http-cache -p:NuGetAudit=true
if ($LASTEXITCODE) { throw 'Restore failed.' }
& $dotnet build InsuranceClaims.slnx -c Release --no-restore
if ($LASTEXITCODE) { throw 'Build failed.' }
foreach ($project in 'Client','Architecture','Setup','Integration') {
    & $dotnet test --project "tests/InsuranceClaims.$project.Tests" -c Release --no-build --no-restore
    if ($LASTEXITCODE) { throw "$project failed." }
}
# Child processes isolate SQL settings and exit codes. Never overlap SQL runs.
foreach ($mode in 'Full','Browser','BrowserMounted','Assessments','AssessmentsMounted') {
    $flags = @()
    if ($mode.StartsWith('Browser')) { $flags += '-Browser' }
    if ($mode.StartsWith('Assessments')) { $flags += '-BrowserAssessments' }
    if ($mode.EndsWith('Mounted')) { $flags += '-BrowserMount' }
    Write-Host "SQL Server 2019 - $mode"
    & powershell.exe -NoProfile -File .\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot $dotnetRoot @flags
    if ($LASTEXITCODE) { throw "SQL $mode failed." }
}
Write-Host "Review skipped tests and record each suite separately for $head."
