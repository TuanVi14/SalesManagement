#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^SalesManagement_T04_AUTH_[0-9]{17}$')]
    [string]$Database
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Windows is required.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$server = 'tcp:TUAN-VI\MSI'
$apiDir = Join-Path $root 'artifacts/publish/t08/api'
$desktopDir = Join-Path $root 'artifacts/publish/t08/desktop'
$api = Join-Path $apiDir 'SalesManagement.Api.exe'
$desktop = Join-Path $desktopDir 'SalesManagement.Desktop.exe'
foreach ($file in @($api, $desktop)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw 'T08 publish is incomplete.' }
}

# The known-password Auth QA fixture is deliberately used instead of the old T07
# admin. Only synthetic data may be entered; do not run another test concurrently.
$sql = @"
SET NOCOUNT ON;
IF UPPER(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI' OR DB_NAME() <> N'$Database'
    THROW 51000, 'Unexpected fixture identity.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE')
    THROW 51000, 'Expected encrypted TCP connection.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id=SCHEMA_ID('dbo')) <> 5 OR
   (SELECT COUNT(*) FROM dbo.Stores) <> 1 OR
   (SELECT COUNT(*) FROM dbo.Users WHERE UsernameNormalized=N'T04-FIXTURE-ADMIN' AND IsActive=1 AND MustChangePassword=0) <> 1
    THROW 51000, 'Fixture or active admin not ready.', 1;
SELECT DB_NAME() AS fixture, net_transport, encrypt_option, auth_scheme FROM sys.dm_exec_connections WHERE session_id=@@SPID;
"@
& sqlcmd -S $server -d $Database -E -N -b -l 5 -Q $sql
if ($LASTEXITCODE -ne 0) { throw 'SQL fixture precheck failed. API not started.' }

# No certificate installation, trust changes, or verification bypass.
$now = Get-Date
$trusted = @(Get-ChildItem Cert:\CurrentUser\My | Where-Object {
    $_.Subject -eq 'CN=localhost' -and $_.HasPrivateKey -and $_.NotBefore -le $now -and $_.NotAfter -gt $now -and
    ((Test-Path -LiteralPath ('Cert:\CurrentUser\Root\' + $_.Thumbprint)) -or
     (Test-Path -LiteralPath ('Cert:\LocalMachine\Root\' + $_.Thumbprint)))
})
if ($trusted.Count -eq 0) { throw 'No existing trusted localhost certificate with private key found. No trust changes were made.' }

$curl = (Get-Command curl.exe -CommandType Application).Source
$process = $null
$work = [IO.Directory]::CreateTempSubdirectory('salesmanagement-t08-desktop-')
$config = Join-Path $work.FullName 'api.json'
try {
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
    try { $listener.Start(); $port = $listener.LocalEndpoint.Port } finally { $listener.Stop() }
    $url = "https://localhost:$port"
    @{
        AllowedHosts = 'localhost'
        Kestrel = @{
            Endpoints = @{ Lan = @{ Url = "https://127.0.0.1:$port" } }
            Certificates = @{ Default = @{ Subject = 'localhost'; Store = 'My'; Location = 'CurrentUser'; AllowInvalid = $false } }
        }
        ConnectionStrings = @{ SalesManagement = "Server=$server;Database=$Database;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5" }
        Auth = @{ SigningKeyBase64 = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }
    } | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $config -Encoding utf8

    $start = [Diagnostics.ProcessStartInfo]::new($api)
    $start.WorkingDirectory = $apiDir
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    $start.RedirectStandardOutput = $true
    $start.RedirectStandardError = $true
    foreach ($key in @($start.Environment.Keys -match '^(ASPNETCORE_|DOTNET_ENVIRONMENT$|Kestrel(__|:)|ConnectionStrings(__|:)|Auth(__|:)|URLS$)')) {
        $null = $start.Environment.Remove($key)
    }
    foreach ($arg in @('--environment', 'Deployment', '--DeploymentConfig', $config)) { $start.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($start)
    $stdout = $process.StandardOutput.BaseStream.CopyToAsync([IO.Stream]::Null)
    $stderr = $process.StandardError.BaseStream.CopyToAsync([IO.Stream]::Null)
    $curlArgs = @('--disable', '--noproxy', '*', '--silent', '--fail', '--resolve', "localhost:${port}:127.0.0.1")
    $live = $null
    foreach ($attempt in 1..20) {
        if ($process.HasExited) { throw "Published API exited (code $($process.ExitCode)). Desktop not started." }
        $live = & $curl @curlArgs --max-time 2 "$url/health/live"
        if ($LASTEXITCODE -eq 0 -and $live -eq 'Healthy') { break }
        Start-Sleep -Milliseconds 400
    }
    if ($LASTEXITCODE -ne 0 -or $live -ne 'Healthy') { throw 'Default-trust HTTPS liveness failed. Desktop not started.' }
    $ready = & $curl @curlArgs --max-time 8 "$url/health/ready"
    if ($LASTEXITCODE -ne 0 -or $ready -ne 'Healthy') { throw 'Default-trust HTTPS readiness failed. Desktop not started.' }
    Write-Host "PASS default-trust HTTPS live/ready for $Database"
    Write-Host "Desktop API URL: $url"
    Write-Host 'Log in as t04-fixture-admin with the password already chosen for this QA fixture.'
    Write-Host 'Use synthetic data only. Closing Desktop stops this API.'
    Start-Process -FilePath $desktop -WorkingDirectory $desktopDir -Environment @{ SALESMANAGEMENT_API_URL = $url } -Wait
} finally {
    if ($process) {
        if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit() }
        $process.Dispose()
    }
    [IO.File]::Delete($config)
    $work.Delete()
}
