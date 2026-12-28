#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^SalesManagement_T04_T(?:09|10)_[0-9]{17}$')]
    [string]$Database,
    [ValidateSet('T09', 'T10')][string]$QaSuite = 'T09',
    [switch]$ProbeOnly,
    [scriptblock]$DesktopAction,
    [switch]$KeepDesktopOpen
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Windows is required.' }
if (($DesktopAction -and $ProbeOnly) -or ($KeepDesktopOpen -and -not $DesktopAction)) {
    throw 'Invalid Desktop action options.'
}
$suite = $QaSuite.ToUpperInvariant()
if ($Database -cnotmatch "\ASalesManagement_T04_${suite}_[0-9]{17}\z") {
    throw 'Fixture database must match the selected QA suite.'
}
$suitePath = $suite.ToLowerInvariant()
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$server = 'tcp:TUAN-VI\MSI'
$apiDir = Join-Path $root "artifacts/publish/$suitePath/api"
$desktopDir = Join-Path $root "artifacts/publish/$suitePath/desktop"
$api = Join-Path $apiDir 'SalesManagement.Api.exe'
$desktop = Join-Path $desktopDir 'SalesManagement.Desktop.exe'
foreach ($file in @($api, $desktop)) {
    if (-not (Test-Path -LiteralPath $file -PathType Leaf)) { throw "$suite publish is incomplete." }
}

# Only the UI fixture bootstrapped for this QA run may be used.
$bootstrap = Join-Path $root "artifacts/test-results/$suitePath-desktop-auth-$Database.trx"
[xml]$report = Get-Content -LiteralPath $bootstrap -Raw
$rows = @($report.TestRun.Results.UnitTestResult)
if ($rows.Count -ne 1 -or $rows[0].outcome -ne 'Passed' -or
    $rows[0].testName -notlike '*AuthAndAdministrationUseSqlServerPermissionsAndSessionState*') {
    throw "Verified $suite QA bootstrap evidence is required."
}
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
& sqlcmd -S $server -d $Database -E -N -b -l 5 -t 15 -Q $sql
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
$work = [IO.Directory]::CreateTempSubdirectory("salesmanagement-$suitePath-desktop-")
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
    $start.Environment['Auth__SigningKeyBase64'] = [Convert]::ToBase64String(
        [Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    foreach ($arg in @('--environment', 'Deployment', '--DeploymentConfig', $config)) { $start.ArgumentList.Add($arg) }
    $process = [Diagnostics.Process]::Start($start)
    $null = $start.Environment.Remove('Auth__SigningKeyBase64')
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
    $listenerOwner = @(Get-NetTCPConnection -LocalAddress '127.0.0.1' -LocalPort $port -State Listen)
    if ($listenerOwner.Count -ne 1 -or $listenerOwner[0].OwningProcess -ne $process.Id) {
        throw 'Published API process does not own the expected HTTPS endpoint. Desktop not started.'
    }
    Write-Host "PASS default-trust HTTPS live/ready for $Database"
    $folder = Join-Path $root "artifacts/$suitePath-desktop-qa/$Database"
    $null = [IO.Directory]::CreateDirectory($folder)
    $stamp = [datetime]::UtcNow.ToString('yyyyMMdd_HHmmss_fff')
    if ($ProbeOnly) {
        $anonymous = [ordered]@{}
        if ($suite -eq 'T10') {
            $probeArgs = @($curlArgs | Where-Object { $_ -ne '--fail' })
            foreach ($kind in @('sale','purchase')) {
                $code = & $curl @probeArgs --max-time 8 --output NUL --write-out '%{http_code}' "$url/api/v1/documents/returns/$kind"
                if ($LASTEXITCODE -ne 0 -or $code -ne '401') {
                    throw "Unexpected anonymous access result for T10 $kind."
                }
                $anonymous[$kind] = [int]$code
            }
        }
        $metadata = Join-Path $folder "https-probe-$stamp.json"
        @{
            database = $Database; apiUrl = $url; apiPid = $process.Id; capturedAt = [datetime]::UtcNow.ToString('o')
            sql = 'Verified encrypted TCP with default trust'; httpsLive = $live; httpsReady = $ready
            anonymousReturnListStatus = $anonymous
            apiSha256 = (Get-FileHash -LiteralPath $api).Hash
            desktopSha256 = (Get-FileHash -LiteralPath $desktop).Hash
        } | ConvertTo-Json | Set-Content -LiteralPath $metadata -Encoding utf8
        Write-Host "HTTPS probe evidence: $metadata"
        return
    }
    Write-Host "Desktop API URL: $url"
    Write-Host 'Log in as t04-fixture-admin with the password already chosen for this QA fixture.'
    Write-Host 'Use synthetic data only. Closing Desktop stops this API.'
    $metadata = Join-Path $folder "launch-$stamp.json"
    $desktopProcess = Start-Process -FilePath $desktop -WorkingDirectory $desktopDir -Environment @{ SALESMANAGEMENT_API_URL = $url } -PassThru
    try {
    @{
        database = $Database; apiUrl = $url; apiPid = $process.Id; tls = 'Windows default trust HTTPS and verified SQL TCP'
        desktopPid = $desktopProcess.Id
        capturedAt = [datetime]::UtcNow.ToString('o'); windows = [Environment]::OSVersion.VersionString
        architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString()
        sdk = (& dotnet --version | Out-String).Trim()
        desktopSha256 = (Get-FileHash -LiteralPath $desktop).Hash
        apiSha256 = (Get-FileHash -LiteralPath $api).Hash
        gitCommit = (& git -C $root rev-parse HEAD | Out-String).Trim()
        gitWorkingTreeDirty = @(& git -C $root status --short).Count -gt 0
    } | ConvertTo-Json | Set-Content -LiteralPath $metadata -Encoding utf8
    Write-Host "Environment evidence: $metadata"
        if ($DesktopAction) {
            $completedAction = [Threading.ManualResetEventSlim]::new($false)
            $watchdog = Start-ThreadJob -ArgumentList $completedAction,$desktopProcess -ScriptBlock {
                param($completion,$ownedDesktop)
                if (-not $completion.Wait([TimeSpan]::FromMinutes(5)) -and -not $ownedDesktop.HasExited) {
                    $ownedDesktop.Kill()
                    'QA Desktop stopped after the five-minute automation deadline.'
                }
            }
            try { & $DesktopAction $metadata }
            finally {
                $completedAction.Set()
                $watchdog | Receive-Job -Wait -AutoRemoveJob
                $completedAction.Dispose()
            }
            if ($KeepDesktopOpen) {
                Write-Host 'Close the QA Desktop when inspection is complete.'
                $desktopProcess.WaitForExit()
            }
        } else {
            $desktopProcess.WaitForExit()
        }
    } finally {
        if (-not $desktopProcess.HasExited) {
            $null = $desktopProcess.CloseMainWindow()
            if (-not $desktopProcess.WaitForExit(3000)) {
                $desktopProcess.Kill()
                $null = $desktopProcess.WaitForExit(5000)
            }
        }
        $desktopProcess.Dispose()
    }
} finally {
    if ($process) {
        if (-not $process.HasExited) { $process.Kill($true); $process.WaitForExit() }
        $process.Dispose()
    }
    [IO.File]::Delete($config)
    $work.Delete()
}
