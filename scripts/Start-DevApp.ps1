# Builds and starts the application on this machine for the Development database. Run from an
# IC_Developer terminal, after the three steps of Invoke-DevSetup.ps1. Stop it with Ctrl+C.
# The one-time sign-in code is shown in this window; it is not sent anywhere.
[CmdletBinding()]
param(
    [ValidateRange(1024, 65535)]
    [int]$Port = 7443,
    # Folder of a .NET SDK that is not on PATH, for example E:\dotnet403
    [string]$DotnetRoot
)

$ErrorActionPreference = 'Stop'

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

$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$project = 'src/Web/InsuranceClaims.Host/InsuranceClaims.Host.csproj'

Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    # Sign-in works only over HTTPS. The certificate is created by you, once, never by this script.
    dotnet dev-certs https --check | Out-Null
    if ($LASTEXITCODE -ne 0) {
        Write-Host 'Refused: this account has no HTTPS development certificate. Run once:  dotnet dev-certs https --trust'
        exit 2
    }

    dotnet restore $project --locked-mode
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    # A full build: an incremental one can leave compressed browser files out.
    dotnet build $project -c Release --no-restore --no-incremental --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

    Write-Host "Open  https://localhost:$Port/sign-in  (Ctrl+C stops the application)"
    Push-Location (Split-Path $project -Parent)
    try {
        dotnet 'bin/Release/net10.0/InsuranceClaims.Host.dll' --environment Development --urls "https://localhost:$Port"
        exit $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
}
finally {
    Pop-Location
}
