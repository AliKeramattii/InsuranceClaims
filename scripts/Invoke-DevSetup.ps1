# One step of preparing the Development database. Run from an IC_Developer terminal, in this order:
#   -Step Secrets     writes the connection string, two new random keys and the Dev provider
#                     switches (SMS, CAPTCHA, file store, file scanner) into this account's User
#                     Secrets. An existing value is never replaced.
#   -Step Migrate     creates or updates the tables of InsuranceClaims_Dev.
#   -Step Bootstrap   creates the first brokerage administrator. Works only once.
#   -Step ResetPassword
#                     sets a new password for one staff login, after a one-time code for its verified
#                     phone. Ends that account's sessions. Development only; not part of first setup.
#   -Step CreateStaffAccount
#                     creates a staff account with a verified phone and no membership, for an
#                     administrator to add. Development only.
#   -Step GrantMemberAdmin
#                     gives an existing brokerage administrator the rights to manage members, for a
#                     brokerage bootstrapped before the command did so itself. Development only.
# No password or key is printed, and none is stored in the repository.
[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Secrets', 'Migrate', 'Bootstrap', 'ResetPassword', 'CreateStaffAccount', 'GrantMemberAdmin')]
    [string]$Step,
    # Detected when omitted: SQLSERVER2019 (baseline, ADR-243), else SQLEXPRESS (ADR-248).
    [string]$Server,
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

# Do not create a development certificate in the IC_Developer profile as a side effect.
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$project = 'src/Web/InsuranceClaims.Host/InsuranceClaims.Host.csproj'

function New-RandomKey {
    $bytes = New-Object byte[] 32
    $generator = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $generator.GetBytes($bytes) } finally { $generator.Dispose() }
    [Convert]::ToBase64String($bytes)
}

Push-Location (Split-Path $PSScriptRoot -Parent)
try {
    if ($Step -eq 'Secrets') {
        if (-not $Server) {
            $installed = Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL' -ErrorAction SilentlyContinue
            $instance = 'SQLSERVER2019', 'SQLEXPRESS' | Where-Object { $installed.$_ } | Select-Object -First 1
            if (-not $instance) {
                Write-Host 'Refused: no SQLSERVER2019 or SQLEXPRESS instance found. Pass -Server explicitly.'
                exit 2
            }
            $Server = "lpc:localhost\$instance"
        }

        # The listing contains the values, so only the names are kept and nothing of it is printed.
        $listing = dotnet user-secrets list --project $project
        if ($LASTEXITCODE -ne 0) {
            Write-Host 'Failed: the User Secrets could not be read.'
            exit 1
        }
        $existing = @($listing | ForEach-Object { ($_ -split ' = ', 2)[0] })
        $listing = $null

        $wanted = [ordered]@{
            'ConnectionStrings:InsuranceClaims' = { "Data Source=$Server;Initial Catalog=InsuranceClaims_Dev;Integrated Security=True;Encrypt=True;TrustServerCertificate=False" }
            'Authentication:OtpKey'             = { New-RandomKey }
            'Identity:PhoneProtectionKey'       = { New-RandomKey }
            'Authentication:UseDevConsoleOtp'   = { 'true' }
            'Authentication:UseDevTestCaptcha'  = { 'true' }
            'Files:UseDevLocalStore'            = { 'true' }
            'Files:UseDevScanner'               = { 'true' }
        }
        $added = [ordered]@{}
        foreach ($name in $wanted.Keys) {
            if ($existing -contains $name) {
                Write-Host "Kept:  $name"
            }
            else {
                $added[$name] = & $wanted[$name]
            }
        }

        if ($added.Count -gt 0) {
            # Through the pipe, so that no value appears on a command line. Windows PowerShell would
            # otherwise start the pipe with a byte order mark, which the JSON reader refuses.
            $previous = [Console]::InputEncoding
            try {
                [Console]::InputEncoding = New-Object System.Text.UTF8Encoding $false
                $OutputEncoding = New-Object System.Text.UTF8Encoding $false
                $added | ConvertTo-Json | dotnet user-secrets set --project $project | Out-Null
            }
            finally {
                [Console]::InputEncoding = $previous
            }
            if ($LASTEXITCODE -ne 0) {
                Write-Host 'Failed: the User Secrets could not be written.'
                exit 1
            }
            foreach ($name in $added.Keys) { Write-Host "Added: $name" }
        }
        Write-Host 'Done. Do not delete Identity:PhoneProtectionKey: stored phone numbers cannot be read without it.'
        exit 0
    }

    $verb = @{
        Migrate       = 'migrate-database'
        Bootstrap     = 'bootstrap-first-admin'
        ResetPassword = 'reset-staff-password'
        CreateStaffAccount = 'create-staff-account'
        GrantMemberAdmin   = 'grant-member-administration'
    }[$Step]
    dotnet restore $project --locked-mode
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    dotnet build $project -c Release --no-restore --nologo -v quiet
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
    # The built program is started directly, so that it owns the console and can hide what is typed.
    dotnet 'src/Web/InsuranceClaims.Host/bin/Release/net10.0/InsuranceClaims.Host.dll' $verb --environment Development
    exit $LASTEXITCODE
}
finally {
    Pop-Location
}
