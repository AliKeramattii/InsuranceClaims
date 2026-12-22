# Local synthetic review only. No shared SQL connection or provider configuration is consumed.
#
#   .\scripts\Start-VisualReview.ps1                         Visual profile (about 50 cases), https://localhost:7543
#   .\scripts\Start-VisualReview.ps1 -Dataset Realistic      about 500 cases
#   .\scripts\Start-VisualReview.ps1 -Dataset Performance    about 10,000 cases (opt-in, slower start)
#   .\scripts\Start-VisualReview.ps1 -Mounted                same host under /insuranceclaims
#   .\scripts\Start-VisualReview.ps1 -Port 7544              a second host beside a running one (own build folder)
#   .\scripts\Start-VisualReview.ps1 -NoBuild                restart quickly with the last build of that port
#   .\scripts\Start-VisualReview.ps1 -Cleanup [-WhatIf]      remove review databases and files left by a forced stop
#
# Stop with Ctrl+C and wait for "Review database and synthetic files removed."
[CmdletBinding(SupportsShouldProcess, DefaultParameterSetName = 'Run')]
param(
    [Parameter(ParameterSetName = 'Run')][ValidateSet('Visual', 'Realistic', 'Performance')][string]$Dataset = 'Visual',
    [Parameter(ParameterSetName = 'Run')][switch]$Mounted,
    [Parameter(ParameterSetName = 'Run')][ValidateRange(1024, 65535)][int]$Port = 7543,
    [Parameter(ParameterSetName = 'Run')][switch]$NoBuild,
    [Parameter(ParameterSetName = 'Cleanup', Mandatory)][switch]$Cleanup
)

$ErrorActionPreference = 'Stop'
$LocalDb = 'Server=(localdb)\MSSQLLocalDB;Database=master;Integrated Security=true'

function Invoke-ReviewCleanup {
    # Only names this launcher creates, only on LocalDB, and never a database with an open session.
    $connection = New-Object System.Data.SqlClient.SqlConnection $LocalDb
    $connection.Open()
    try {
        $query = $connection.CreateCommand()
        $query.CommandText = @'
SELECT d.name, (SELECT COUNT(*) FROM sys.dm_exec_sessions s WHERE s.database_id = d.database_id) AS sessions
FROM sys.databases d WHERE d.name LIKE 'InsuranceClaims[_]Review[_]%'
'@
        $reader = $query.ExecuteReader()
        $found = @()
        while ($reader.Read()) { $found += [pscustomobject]@{ Name = $reader.GetString(0); Sessions = $reader.GetInt32(1) } }
        $reader.Close()
        $kept = @()
        $removed = 0
        foreach ($db in $found) {
            if ($db.Name -cnotmatch '^InsuranceClaims_Review_[0-9a-f]{32}$') { Write-Host "Skipped (unexpected name): $($db.Name)"; $kept += $db.Name; continue }
            if ($db.Sessions -gt 0) { Write-Host "Kept (in use by a running review host): $($db.Name)"; $kept += $db.Name; continue }
            if ($PSCmdlet.ShouldProcess($db.Name, 'DROP DATABASE')) {
                $drop = $connection.CreateCommand()
                $drop.CommandText = "DROP DATABASE [$($db.Name)]"
                [void]$drop.ExecuteNonQuery()
                Write-Host "Removed database $($db.Name)"
                $removed++
            }
            else { $kept += $db.Name }
        }
        foreach ($folder in Get-ChildItem -Path ([IO.Path]::GetTempPath()) -Directory -Filter 'ic-review-files-*' -ErrorAction SilentlyContinue) {
            if ($folder.Name -cnotmatch '^ic-review-files-([0-9a-f]{32})$') { continue }
            $owner = "InsuranceClaims_Review_$($Matches[1])"
            if ($kept -contains $owner) { Write-Host "Kept files of a running host: $($folder.Name)"; continue }
            # A host started before databases and folders shared one identifier has an unpaired folder.
            if (($found.Name -notcontains $owner) -and $kept.Count -gt 0) { Write-Host "Kept unpaired files while a review host runs: $($folder.Name)"; continue }
            if ($PSCmdlet.ShouldProcess($folder.FullName, 'Remove synthetic review files')) {
                Remove-Item -LiteralPath $folder.FullName -Recurse -Force
                Write-Host "Removed files $($folder.Name)"
                $removed++
            }
        }
        if ($removed -eq 0) { Write-Host 'Nothing removed.' }
    }
    finally { $connection.Close() }
}

Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    if (!(Get-Command SqlLocalDB.exe -ErrorAction SilentlyContinue)) { throw 'SQL Server LocalDB is required.' }
    if ($Cleanup) { Invoke-ReviewCleanup; return }
    if ($env:IC_TEST_SQL) { throw 'Use a fresh terminal without IC_TEST_SQL.' }
    dotnet dev-certs https --check --trust --quiet
    if ($LASTEXITCODE) { throw 'A trusted localhost development certificate is required. Run dotnet dev-certs https --trust once.' }
    $project = 'tests/InsuranceClaims.Integration.Tests'
    # A second port gets its own output folder, so a running host never blocks the build.
    $output = if ($Port -eq 7543) { "$project/bin/VisualReview/net10.0" } else { "$project/bin/VisualReview-$Port" }
    $build = @('-c', 'Release', '--no-restore', '-p:VisualReview=true', '-v:q')
    if ($Port -ne 7543) { $build += "-p:OutputPath=bin/VisualReview-$Port/" }
    if (-not $NoBuild) {
        dotnet restore $project --locked-mode -p:NuGetAudit=true
        if ($LASTEXITCODE) { throw 'Restore failed.' }
        dotnet build $project @build
        if ($LASTEXITCODE) { throw "Build failed. If another review host is running on port 7543, close it or use -Port 7544." }
    }
    elseif (!(Test-Path "$output/InsuranceClaims.Integration.Tests.dll")) { throw "No previous build for port $Port. Run once without -NoBuild." }
    $options = @('--profile', $Dataset.ToLowerInvariant())
    if ($Mounted) { $options += '--mounted' }
    if ($Dataset -eq 'Performance') { Write-Host 'Performance profile: seeding about 10,000 cases took about 20 seconds on the baseline machine; allow up to two minutes.' }
    $env:IC_REVIEW_PORT = "$Port"
    try { dotnet "$output/InsuranceClaims.Integration.Tests.dll" @options }
    finally { Remove-Item Env:IC_REVIEW_PORT -ErrorAction SilentlyContinue }
    if ($LASTEXITCODE) { throw 'Review host failed.' }
}
finally { Pop-Location }
