[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^[a-fA-F0-9]{40}$')][string]$ExpectedSha,
    [switch]$Sql,
    [Uri[]]$Staging = @()
)

$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
try {
    $branch = 'dev/atefeh-backend-continuation'
    $head = git -c safe.directory=C:/Projects/InsuranceClaims rev-parse HEAD
    $actual = git -c safe.directory=C:/Projects/InsuranceClaims branch --show-current
    $remote = git -c safe.directory=C:/Projects/InsuranceClaims ls-remote origin "refs/heads/$branch"
    if ($LASTEXITCODE -or $actual -ne $branch -or $head -ne $ExpectedSha -or
        ($remote -split '\s+')[0] -ne $head) { throw 'Unverified checkout' }
    git -c safe.directory=C:/Projects/InsuranceClaims diff --quiet HEAD --
    if ($LASTEXITCODE) { throw 'Tracked changes detected' }
    Write-Output "V1-F03 $head"
    if ($Sql) {
        if ($Staging.Count) { throw 'Run the isolated SQL test and the staging check separately' }
        foreach ($mode in 'Providers','FeatureFlags','Browser','BrowserMounted') {
            $options = @{ Server='lpc:localhost\SQLSERVER2019'; DotnetRoot='C:\Program Files\dotnet' }
            if ($mode -eq 'BrowserMounted') { $options.Browser = $true; $options.BrowserMount = $true }
            else { $options[$mode] = $true }
            if ($options.Browser) {
                $env:IC_TEST_CHROME = Join-Path $env:ProgramFiles 'Google\Chrome\Application\chrome.exe'
                if (!(Test-Path -LiteralPath $env:IC_TEST_CHROME)) { throw 'Chrome is required' }
            }
            Write-Output "Testing $mode on $head"
            & "$PSScriptRoot\Test-SqlIntegration.ps1" @options
            if ($LASTEXITCODE) { throw "Failed $mode" }
        }
        return
    }
    if (!$Staging.Count) { throw 'Supply authorized non-production HTTPS base URLs or use -Sql' }
    Add-Type -AssemblyName System.Net.Http
    $handler = [System.Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseCookies = $false
    $client = [System.Net.Http.HttpClient]::new($handler)
    $client.Timeout = [TimeSpan]::FromSeconds(10)
    try {
        foreach ($site in $Staging) {
            if (!$site.IsAbsoluteUri -or $site.Scheme -ne 'https' -or $site.UserInfo -or $site.Query -or $site.Fragment -or
                $site.IdnHost.TrimEnd('.') -match '(^|\.)invalid$' -or
                $site.AbsolutePath -notin '/','/insuranceclaims','/insuranceclaims/') { throw 'Invalid staging URL' }
            $base = $site.AbsoluteUri.TrimEnd('/')
            foreach ($path in '/health/live','/health/ready','/api/platform/providers','/sign-in') {
                $response = $client.GetAsync("$base$path").GetAwaiter().GetResult()
                try {
                    $code = [int]$response.StatusCode
                    if ($path -eq '/api/platform/providers') {
                        if ($code -notin 401,403,404) { throw "Unexpected anonymous status $code" }
                    } elseif ($code -ne 200) { throw "$path returned $code" }
                    if ($path.StartsWith('/health/')) {
                        if ($response.Content.ReadAsStringAsync().GetAwaiter().GetResult().Trim() -ne 'Healthy') {
                            throw "Dependency check failed at $path"
                        }
                    }
                    if ($path -eq '/sign-in' -and !$response.Headers.Contains('Content-Security-Policy')) {
                        throw 'Missing CSP'
                    }
                    Write-Output "$base$path $code PASS"
                } finally { $response.Dispose() }
            }
        }
    } finally { $client.Dispose() }
} finally { Pop-Location }
