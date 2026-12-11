# One-time setup of the local SQL Server 2022 Express instance for development and test (ADR-248).
# Run in an ELEVATED Windows PowerShell as a Windows account that is sysadmin on the instance.
# Safe to run again: existing objects are checked and reused.
#
# Changes made on this computer:
#   1. Local Windows user IC_Developer (member of Users only, never Administrators).
#   2. Self-signed server certificate for localhost, so connections can be encrypted AND validated.
#      The private key is not exportable. The public certificate is added to LocalMachine\Root.
#   3. The instance is configured to use that certificate and is restarted once.
#   4. InsuranceClaims_Dev and InsuranceClaims_Test (compatibility level 150) with a least-privilege
#      login and user, through scripts\sql\Prepare-InsuranceClaimsDevelopment.sql.
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'

$instance = 'SQLEXPRESS'
$serviceName = 'MSSQL$SQLEXPRESS'
$serviceAccount = 'NT Service\MSSQL$SQLEXPRESS'
$server = "lpc:localhost\$instance"
$accountName = 'IC_Developer'
$certName = 'InsuranceClaims local SQL Server'
$prepare = Join-Path $PSScriptRoot 'sql\Prepare-InsuranceClaimsDevelopment.sql'

function Write-Step([string]$text) { Write-Host "`n=== $text" }

Write-Step '1/6 Preflight (read-only)'
$principal = [Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw 'Run this script in an elevated PowerShell (Run as administrator).'
}
$instanceId = (Get-ItemProperty 'HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\Instance Names\SQL').$instance
if (-not $instanceId) { throw "SQL Server instance $instance was not found." }
if ((Get-Service -Name $serviceName).Status -ne 'Running') { throw "Service $serviceName is not running." }
$sqlcmd = (Get-Command sqlcmd.exe).Source
$probe = & $sqlcmd -S $server -E -l 10 -b -h -1 -W -Q "SET NOCOUNT ON; SELECT CONCAT(CONVERT(nvarchar(10), SERVERPROPERTY('ProductMajorVersion')), '|', IS_SRVROLEMEMBER('sysadmin'));"
if ($LASTEXITCODE -ne 0) { throw "Cannot connect to $server : $probe" }
if ("$probe".Trim() -ne '16|1') {
    throw "Expected SQL Server major version 16 and a sysadmin setup account (got version|sysadmin = $probe). Nothing was changed."
}
$netLib = "HKLM:\SOFTWARE\Microsoft\Microsoft SQL Server\$instanceId\MSSQLServer\SuperSocketNetLib"
$configuredThumbprint = (Get-ItemProperty $netLib).Certificate
$cert = Get-ChildItem Cert:\LocalMachine\My |
    Where-Object { $_.FriendlyName -eq $certName -and $_.NotAfter -gt (Get-Date).AddDays(30) } |
    Sort-Object NotAfter -Descending | Select-Object -First 1
if ($configuredThumbprint -and (-not $cert -or $configuredThumbprint -ne $cert.Thumbprint)) {
    throw "The instance already uses another certificate ($configuredThumbprint). Nothing was changed; review it first."
}
Write-Host "OK: $server, version 16, setup account is sysadmin."

Write-Step '2/6 Local Windows user IC_Developer'
$account = Get-LocalUser -Name $accountName -ErrorAction SilentlyContinue
if (-not $account) {
    $password = Read-Host "Choose a password for the new local user $accountName" -AsSecureString
    try {
        $account = New-LocalUser -Name $accountName -Password $password -FullName 'InsuranceClaims_Developer'
    }
    finally {
        $password.Dispose()
    }
    Write-Host "Created $accountName."
}
else {
    Write-Host "$accountName already exists; reusing it."
}
if (-not $account.Enabled) { throw "$accountName is disabled." }
if (Get-LocalGroupMember -SID 'S-1-5-32-544' | Where-Object { $_.SID -eq $account.SID }) {
    throw "$accountName is a local administrator. It must be a standard user."
}
try { Add-LocalGroupMember -SID 'S-1-5-32-545' -Member $account }
catch [Microsoft.PowerShell.Commands.MemberExistsException] { }
Write-Host "OK: $accountName is a standard user."

Write-Step '3/6 Server certificate'
if (-not $cert) {
    $cert = New-SelfSignedCertificate -Subject 'CN=localhost' -DnsName 'localhost', $env:COMPUTERNAME `
        -FriendlyName $certName -CertStoreLocation Cert:\LocalMachine\My `
        -Provider 'Microsoft RSA SChannel Cryptographic Provider' -KeySpec KeyExchange -KeyLength 2048 `
        -KeyExportPolicy NonExportable -HashAlgorithm SHA256 `
        -TextExtension '2.5.29.37={text}1.3.6.1.5.5.7.3.1' -NotAfter (Get-Date).AddYears(2)
}
$keyName = $cert.PrivateKey.CspKeyContainerInfo.UniqueKeyContainerName
$keyFile = Join-Path $env:ProgramData "Microsoft\Crypto\RSA\MachineKeys\$keyName"
& icacls.exe $keyFile /grant "${serviceAccount}:R" | Out-Null
if ($LASTEXITCODE -ne 0) { throw 'Could not give the SQL Server service read access to the private key.' }
if (-not (Test-Path "Cert:\LocalMachine\Root\$($cert.Thumbprint)")) {
    $publicFile = Join-Path $env:TEMP "ic-sql-$($cert.Thumbprint).cer"
    Export-Certificate -Cert $cert -FilePath $publicFile | Out-Null
    try { Import-Certificate -FilePath $publicFile -CertStoreLocation Cert:\LocalMachine\Root | Out-Null }
    finally { Remove-Item $publicFile -ErrorAction SilentlyContinue }
}
Write-Host "OK: certificate $($cert.Thumbprint), valid until $($cert.NotAfter.ToString('yyyy-MM-dd'))."

Write-Step '4/6 Configure the instance and restart it'
if ($configuredThumbprint -ne $cert.Thumbprint) {
    Set-ItemProperty $netLib -Name Certificate -Value $cert.Thumbprint.ToLowerInvariant()
    try {
        Restart-Service -Name $serviceName -Force
    }
    catch {
        Set-ItemProperty $netLib -Name Certificate -Value ''
        Start-Service -Name $serviceName
        throw "The instance did not start with the new certificate. The setting was reverted. $_"
    }
    Write-Host "OK: $serviceName restarted."
}
else {
    Write-Host 'OK: already configured; no restart.'
}

Write-Step '5/6 Verify an encrypted, validated connection'
$check = & $sqlcmd -S $server -E -N -l 30 -b -h -1 -W -Q "SET NOCOUNT ON; SELECT encrypt_option FROM sys.dm_exec_connections WHERE session_id = @@SPID;"
if ($LASTEXITCODE -ne 0 -or "$check".Trim() -ne 'TRUE') { throw "Encrypted connection with certificate validation failed: $check" }
Write-Host 'OK: connection is encrypted and the certificate is trusted.'

Write-Step '6/6 Databases, login and permissions (preview, then apply)'
$connection = @('-S', $server, '-E', '-N', '-l', '30', '-b', '-X1', '-W', '-s', '|', '-d', 'master', '-i', $prepare)
& $sqlcmd @connection -v 'Apply=0'
if ($LASTEXITCODE -ne 0) { throw 'SQL preview failed. No database or login was created.' }
& $sqlcmd @connection -v 'Apply=1'
if ($LASTEXITCODE -ne 0) { throw 'SQL provisioning stopped. Review the output above before retrying.' }

Write-Host "`nSETUP COMPLETE. Next: verify and run the tests as $accountName (docs\tasks\TASK-032-SQL-SETUP.md)."
