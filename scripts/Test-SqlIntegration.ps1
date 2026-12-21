# Runs the SQL Server integration tests. Must be started from an IC_Developer terminal.
# The connection uses Windows authentication; no password or secret is involved.
[CmdletBinding()]
param(
    # Detected when omitted: SQLSERVER2019 (baseline, ADR-243), else SQLEXPRESS (ADR-248).
    [ValidateSet('lpc:localhost\SQLSERVER2019', 'lpc:localhost\SQLEXPRESS')]
    [string]$Server,
    # Folder of a .NET SDK that is not on PATH, for example E:\dotnet403
    [string]$DotnetRoot,
    [switch]$Browser,
    [switch]$BrowserMount,
    [switch]$BrowserAssessments,
    [switch]$Assessments,
    [switch]$Claims,
    [switch]$FeatureFlags,
    [switch]$Portal,
    [switch]$Specialized,
    [switch]$Providers,
    [switch]$Candidate,
    [switch]$Attachments
)

$ErrorActionPreference = 'Stop'

if ($BrowserMount -and -not ($Browser -or $BrowserAssessments)) {
    throw '-BrowserMount requires -Browser or -BrowserAssessments.'
}
if (@($Browser, $BrowserAssessments, $Assessments, $Claims, $FeatureFlags, $Portal, $Attachments, $Specialized, $Providers).Where({ $_ }).Count -gt 1) {
    throw 'Select one targeted suite per run.'
}

if (-not $Server) {
    $installed = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL' -ErrorAction SilentlyContinue
    $instance = 'SQLSERVER2019', 'SQLEXPRESS' | Where-Object { $installed.$_ } | Select-Object -First 1
    if (-not $instance) {
        Write-Host 'Refused: no SQLSERVER2019 or SQLEXPRESS instance found. Pass -Server explicitly.'
        exit 2
    }
    $Server = "lpc:localhost\$instance"
}
Write-Host "SQL Server: $Server"

$account = [Security.Principal.WindowsIdentity]::GetCurrent().Name
if ($account -ne "$env:COMPUTERNAME\IC_Developer") {
    Write-Host "Refused: run this from an IC_Developer terminal (current account: $account)."
    exit 2
}

if ($DotnetRoot) {
    $env:DOTNET_ROOT = $DotnetRoot
    $env:DOTNET_MULTILEVEL_LOOKUP = '0'
    $env:PATH = "$DotnetRoot;$env:PATH"
}

$repoRoot = Split-Path $PSScriptRoot -Parent
if ($Browser -or $BrowserAssessments) {
    $node = Get-Command 'node' -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $node) {
        throw 'Node.js is required on PATH for IC_Developer. Use a current Node.js 22.x, 24.x or 26.x release.'
    }
    & $node.Source (Join-Path $repoRoot 'tests/InsuranceClaims.Integration.Tests/Browser/ui-real.mjs') --check
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
}

# Do not create a development certificate in the IC_Developer profile as a side effect.
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$connectionString = "Data Source=$Server;Initial Catalog=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5"
$connection = New-Object System.Data.SqlClient.SqlConnection $connectionString
try {
    $connection.Open()
    $command = $connection.CreateCommand()
    try {
        $command.CommandText = @'
SELECT DB_NAME(), CONVERT(nvarchar(128), SERVERPROPERTY('InstanceName')), ORIGINAL_LOGIN(),
       compatibility_level, IS_SRVROLEMEMBER('sysadmin'), IS_SRVROLEMEMBER('serveradmin'),
       IS_SRVROLEMEMBER('securityadmin'), IS_SRVROLEMEMBER('dbcreator')
FROM sys.databases WHERE name = DB_NAME();
'@
        $reader = $command.ExecuteReader()
        $expectedInstance = $Server.Split('\')[-1]
        if (-not $reader.Read() -or $reader.GetString(0) -ne 'InsuranceClaims_Test' -or
            $reader.GetString(1) -ne $expectedInstance -or $reader.GetString(2) -ne $account -or
            $reader.GetByte(3) -ne 150 -or @(4..7 | Where-Object { $reader.IsDBNull($_) -or $reader.GetInt32($_) -ne 0 }).Count) {
            throw 'Unexpected SQL database, instance, login, compatibility level, or server role.'
        }
    }
    finally { $command.Dispose() }
}
catch {
    Write-Error "SQL preflight failed. Check Integrated Authentication, the local test database and its TLS certificate. $($_.Exception.Message)"
    exit 2
}
finally { $connection.Dispose() }

Write-Host "Verified: $Server / InsuranceClaims_Test / $account"
$env:IC_TEST_SQL = $connectionString
$project = 'tests/InsuranceClaims.Integration.Tests/InsuranceClaims.Integration.Tests.csproj'
$previousBrowserSetting = [Environment]::GetEnvironmentVariable('IC_TEST_BROWSER', 'Process')
$previousBrowserMount = [Environment]::GetEnvironmentVariable('IC_TEST_BROWSER_MOUNT', 'Process')
$previousAssessmentBrowserSetting = [Environment]::GetEnvironmentVariable('IC_TEST_BROWSER_ASSESSMENTS', 'Process')

Push-Location $repoRoot
try {
    dotnet restore $project --locked-mode
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    $testArgs = @('test', '--project', $project, '-c', 'Release', '--no-restore')
    $env:IC_TEST_BROWSER = if ($Browser) { '1' } else { '0' }
    $env:IC_TEST_BROWSER_ASSESSMENTS = if ($BrowserAssessments) { '1' } else { '0' }
    $env:IC_TEST_BROWSER_MOUNT = if ($BrowserMount) { '/insuranceclaims' } else { '' }
    if ($Candidate) {
        $testArgs += @('--fail-skips', 'on')
        if (!$Browser -and !$BrowserAssessments) {
            # These two methods each run with their own host at both mounts after the full suite.
            $testArgs += @('--filter-not-method', '*BrowserCompletesTheCaseJourneyAcrossTwoMemberships*',
                          '--filter-not-method', '*BrowserCompletesTheAssessmentJourney*')
        }
    }
    if ($Browser) {
        $testArgs += @('--filter-class', 'InsuranceClaims.Integration.Tests.SqlAuthenticationTests',
            '--filter-method', '*BrowserCompletesTheCaseJourneyAcrossTwoMemberships*',
            '--output', 'Detailed')
    }
    if ($FeatureFlags) {
        $testArgs += @('--filter-class', 'InsuranceClaims.Integration.Tests.SqlPlatformOrganizationTests',
            '--filter-method', '*OptionalFeatureChangesBindMfaAndVersionAndKeepTenantAudit*',
            '--output', 'Detailed')
    }
    if ($Providers) {
        foreach ($suite in 'SqlSchemaTests','SqlConstraintTests','SqlDraftCaseTests','SqlInAppNotificationTests',
            'SqlTenantIsolationTests','SqlAuthenticationTests','SqlPersonalAuthenticationTests','SqlAttachmentTests') {
            $testArgs += @('--filter-class', "InsuranceClaims.Integration.Tests.$suite")
        }
        $testArgs += @('--filter-not-method', '*Browser*', '--output', 'Detailed')
    }
    if ($Specialized) {
        foreach ($suite in 'SqlSchemaTests', 'SqlConstraintTests', 'SqlCaseReviewTests', 'SqlDraftCaseTests',
            'SqlCasePartiesTests', 'SqlReviewCommandTests', 'SqlAuthorizationTests') {
            $testArgs += @('--filter-class', "InsuranceClaims.Integration.Tests.$suite")
        }
        $testArgs += @('--output', 'Detailed')
    }
    if ($Attachments) {
        $testArgs += @('--filter-class', 'InsuranceClaims.Integration.Tests.SqlAttachmentTests', '--output', 'Detailed')
    }
    if ($Assessments) {
        $testArgs += @('--filter-class', 'InsuranceClaims.Integration.Tests.SqlAssessmentTests',
            '--filter-not-method', '*BrowserCompletesTheAssessmentJourney*', '--output', 'Detailed')
    }
    if ($Portal) {
        $testArgs += @('--filter-class', 'InsuranceClaims.Integration.Tests.SqlPersonalAuthenticationTests',
            '--filter-class', 'InsuranceClaims.Integration.Tests.SqlInAppNotificationTests',
            '--filter-class', 'InsuranceClaims.Integration.Tests.SqlTenantIsolationTests', '--output', 'Detailed')
    }
    if ($Claims) {
        $testArgs += @('--filter-class', 'InsuranceClaims.Integration.Tests.SqlClaimDraftTests',
            '--filter-class', 'InsuranceClaims.Integration.Tests.SqlClaimReviewCycleTests',
            '--filter-class', 'InsuranceClaims.Integration.Tests.SqlCaseReopenTests',
            '--filter-class', 'InsuranceClaims.Integration.Tests.SqlOrganizationRelationshipTests', '--output', 'Detailed')
    }
    if ($BrowserAssessments) {
        $testArgs += @('--filter-class', 'InsuranceClaims.Integration.Tests.SqlAssessmentTests',
            '--filter-method', '*BrowserCompletesTheAssessmentJourney*', '--output', 'Detailed')
    }
    dotnet @testArgs
    exit $LASTEXITCODE
}
finally {
    Pop-Location
    Remove-Item Env:IC_TEST_SQL -ErrorAction SilentlyContinue
    [Environment]::SetEnvironmentVariable('IC_TEST_BROWSER', $previousBrowserSetting, 'Process')
    [Environment]::SetEnvironmentVariable('IC_TEST_BROWSER_MOUNT', $previousBrowserMount, 'Process')
    [Environment]::SetEnvironmentVariable('IC_TEST_BROWSER_ASSESSMENTS', $previousAssessmentBrowserSetting, 'Process')
}
