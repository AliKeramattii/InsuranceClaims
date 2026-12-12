# Builds and starts the application on this machine for the Development database. Run from an
# IC_Developer terminal, after the three steps of Invoke-DevSetup.ps1. Stop it with Ctrl+C.
# The one-time sign-in code is shown in this window; it is not sent anywhere.
# -TestBrands adds the two synthetic brokerage brands of test-brands.json, to look at branding:
# /b/test-a/sign-in and /b/test-b/sign-in. With -TestBrandAOrganizationId, a member of that
# organization also sees brand A after signing in. Nothing is stored.
[CmdletBinding()]
param(
    [ValidateRange(1024, 65535)]
    [int]$Port = 7443,
    # Folder of a .NET SDK that is not on PATH, for example E:\dotnet403
    [string]$DotnetRoot,
    [switch]$TestBrands,
    [Guid]$TestBrandAOrganizationId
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

    $brandArguments = @()
    if ($TestBrands) {
        $brands = Get-Content (Join-Path $PSScriptRoot 'test-brands.json') -Raw -Encoding UTF8 | ConvertFrom-Json
        foreach ($brand in $brands.PSObject.Properties) {
            foreach ($setting in $brand.Value.PSObject.Properties) {
                $brandArguments += "--Branding:Brokerages:$($brand.Name):$($setting.Name)=$($setting.Value)"
            }
        }
        if ($TestBrandAOrganizationId -ne [Guid]::Empty) {
            $brandArguments += "--Branding:Brokerages:test-a:OrganizationId=$TestBrandAOrganizationId"
        }
    }

    Write-Host "Open  https://localhost:$Port/sign-in  (Ctrl+C stops the application)"
    if ($TestBrands) {
        Write-Host "Test brands:  https://localhost:$Port/b/test-a/sign-in   https://localhost:$Port/b/test-b/sign-in"
    }
    Push-Location (Split-Path $project -Parent)
    try {
        dotnet 'bin/Release/net10.0/InsuranceClaims.Host.dll' --environment Development --urls "https://localhost:$Port" @brandArguments
        exit $LASTEXITCODE
    }
    finally {
        Pop-Location
    }
}
finally {
    Pop-Location
}
