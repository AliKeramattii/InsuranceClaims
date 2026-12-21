# Local synthetic review only. No shared SQL connection or provider configuration is consumed.
[CmdletBinding()]
param([switch]$Mounted)

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    if ($env:IC_TEST_SQL) { throw 'Use a fresh terminal without IC_TEST_SQL.' }
    if (!(Get-Command SqlLocalDB.exe -ErrorAction SilentlyContinue)) { throw 'SQL Server LocalDB is required.' }
    dotnet dev-certs https --check --trust --quiet
    if ($LASTEXITCODE) { throw 'A trusted localhost development certificate is required. Run dotnet dev-certs https --trust once.' }
    $project = 'tests/InsuranceClaims.Integration.Tests'
    dotnet restore $project --locked-mode -p:NuGetAudit=true
    if ($LASTEXITCODE) { throw 'Restore failed.' }
    dotnet build $project -c Release --no-restore -p:VisualReview=true -v:q
    if ($LASTEXITCODE) { throw 'Build failed.' }
    $options = @()
    if ($Mounted) { $options += '--mounted' }
    dotnet "$project/bin/VisualReview/net10.0/InsuranceClaims.Integration.Tests.dll" @options
    if ($LASTEXITCODE) { throw 'Review host failed.' }
}
finally { Pop-Location }
