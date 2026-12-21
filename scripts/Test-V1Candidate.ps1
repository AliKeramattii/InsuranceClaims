# Run from the repository root in an isolated IC_Developer test session.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[0-9a-f]{40}$')][string]$ExpectedSha,
    [Uri[]]$Staging = @()
)

$ErrorActionPreference = 'Stop'
if ($env:USERNAME -ne 'IC_Developer' -or $env:IC_TEST_SQL) {
    throw 'Use a fresh IC_Developer terminal without IC_TEST_SQL.'
}
$root = (Get-Location).Path.Replace('\','/')
if ($root -ne 'C:/Projects/InsuranceClaims') { throw 'Unexpected working directory.' }
function Assert-CandidateRevision {
    $branch = git -c safe.directory=$root branch --show-current
    if ($LASTEXITCODE -or $branch -ne 'dev/atefeh-backend-continuation') { throw 'Unexpected branch.' }
    $head = git -c safe.directory=$root rev-parse HEAD
    if ($LASTEXITCODE -or $head -ne $ExpectedSha) { throw 'Candidate SHA mismatch.' }
    $changes = git -c safe.directory=$root status --porcelain --untracked-files=no
    if ($LASTEXITCODE -or $changes) { throw 'Tracked files differ from candidate.' }
}
function Assert-RemoteRevision {
    $remote = git -c safe.directory=$root ls-remote --exit-code origin refs/heads/dev/atefeh-backend-continuation
    if ($LASTEXITCODE -or ($remote -split '\s+')[0] -ne $ExpectedSha) { throw 'Remote SHA mismatch.' }
}
Assert-CandidateRevision
Assert-RemoteRevision
Write-Host "Testing $ExpectedSha"
$evidence = Join-Path $root "artifacts/candidate/$ExpectedSha"
$dotnetRoot = 'C:\Program Files\dotnet'
$dotnet = Join-Path $dotnetRoot 'dotnet.exe'
$env:IC_TEST_CHROME = Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'
if (!(Test-Path -LiteralPath $env:IC_TEST_CHROME)) { throw 'Chrome is required.' }
foreach ($key in 'IC_FE','IC_FE04','IC_FE05','IC_FE06','IC_FE07') {
    [Environment]::SetEnvironmentVariable(($key+'_SCREENSHOTS'),(Join-Path $evidence $key))
}
$env:IC_BROWSER_TLS_PROBE = '1'
$env:IC_BROWSER_TLS_DIAGNOSTICS = '1'
$env:IC_REPORT_SAMPLES = Join-Path $evidence 'reports'
& $dotnet restore InsuranceClaims.slnx --locked-mode --force --no-http-cache -p:NuGetAudit=true
if ($LASTEXITCODE) { throw 'Restore failed.' }
& $dotnet build InsuranceClaims.slnx -c Release --no-restore
if ($LASTEXITCODE) { throw 'Build failed.' }
& $dotnet restore tools/PrivatePdf --locked-mode --force --no-http-cache -p:NuGetAudit=true
if ($LASTEXITCODE) { throw 'PrivatePdf restore failed.' }
$worker = Join-Path $evidence 'worker'
& $dotnet publish tools/PrivatePdf -c Release --no-restore -o $worker
if ($LASTEXITCODE) { throw 'PrivatePdf publish failed.' }
$env:IC_PDF_WORKER = (Resolve-Path (Join-Path $worker 'PrivatePdf.exe')).Path
& "$PSScriptRoot\Test-ReportSamples.ps1"
foreach ($project in 'Client','Architecture','Setup') {
    & $dotnet test --project "tests/InsuranceClaims.$project.Tests" -c Release --no-build --no-restore --fail-skips on
    if ($LASTEXITCODE) { throw "$project failed." }
}
# Full runs Integration once with SQL, including schema, provider/feature flag, tenant, file,
# payment, report and mocked UI regressions. Only the four opt-in SQL journeys run separately.
# Child processes isolate SQL settings and exit codes. Never overlap SQL runs.
foreach ($mode in 'Full','Browser','BrowserMounted','Assessments','AssessmentsMounted') {
    Assert-CandidateRevision
    $flags = @('-Candidate')
    if ($mode.StartsWith('Browser')) { $flags += '-Browser' }
    if ($mode.StartsWith('Assessments')) { $flags += '-BrowserAssessments' }
    if ($mode.EndsWith('Mounted')) { $flags += '-BrowserMount' }
    Write-Host "SQL Server 2019 - $mode"
    & powershell.exe -NoProfile -ExecutionPolicy RemoteSigned -File .\scripts\Test-SqlIntegration.ps1 -Server 'lpc:localhost\SQLSERVER2019' -DotnetRoot $dotnetRoot @flags
    if ($LASTEXITCODE) { throw "SQL $mode failed." }
}
Assert-CandidateRevision
Assert-RemoteRevision
if ($Staging.Count) {
    & "$PSScriptRoot\Test-V1F03.ps1" -ExpectedSha $ExpectedSha -Staging $Staging
    Write-Host 'HTTPS probes only. Record deployed revision and real browser acceptance separately.'
} else { Write-Warning 'Staging NOT RUN. Release remains blocked.' }
Write-Host "Record each suite separately for $ExpectedSha. Manual, provider, restore and M7 evidence remain independent."
