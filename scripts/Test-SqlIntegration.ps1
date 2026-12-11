# Runs the SQL Server integration tests. Must be started from an IC_Developer terminal.
# The connection uses Windows authentication; no password or secret is involved.
[CmdletBinding()]
param(
    # Detected when omitted: SQLSERVER2019 (baseline, ADR-243), else SQLEXPRESS (ADR-248).
    [string]$Server,
    # Folder of a .NET SDK that is not on PATH, for example E:\dotnet403
    [string]$DotnetRoot
)

$ErrorActionPreference = 'Stop'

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
if ($account.Split('\')[-1] -ne 'IC_Developer') {
    Write-Host "Refused: run this from an IC_Developer terminal (current account: $account)."
    exit 2
}

if ($DotnetRoot) {
    $env:DOTNET_ROOT = $DotnetRoot
    $env:DOTNET_MULTILEVEL_LOOKUP = '0'
    $env:PATH = "$DotnetRoot;$env:PATH"
}

# Do not create a development certificate in the IC_Developer profile as a side effect.
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:IC_TEST_SQL = "Data Source=$Server;Initial Catalog=InsuranceClaims_Test;Integrated Security=True;Encrypt=True;TrustServerCertificate=False"
$project = 'tests/InsuranceClaims.Integration.Tests/InsuranceClaims.Integration.Tests.csproj'

Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    dotnet restore $project --locked-mode
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    dotnet test --project $project -c Release --no-restore
    exit $LASTEXITCODE
}
finally {
    Pop-Location
    Remove-Item Env:IC_TEST_SQL -ErrorAction SilentlyContinue
}
