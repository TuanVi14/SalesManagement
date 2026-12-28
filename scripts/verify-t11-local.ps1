#Requires -Version 7.4
[CmdletBinding(DefaultParameterSetName = 'Full')]
param(
    [Parameter(ParameterSetName = 'Sql')][switch]$SqlOnly,
    [Parameter(ParameterSetName = 'Desktop')][switch]$DesktopOnly
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) { throw 'Run this verifier on Windows.' }
$server = 'tcp:TUAN-VI\MSI'
$stamp = [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
$paymentFixture = "SalesManagement_T04_T11_$stamp"
$fixtures = [ordered]@{}
if (-not $DesktopOnly) { $fixtures.SALESMANAGEMENT_PAYMENTS_TEST_SQL_CONNECTION = $paymentFixture }
if (-not $SqlOnly -and -not $DesktopOnly) {
    $fixtures.SALESMANAGEMENT_RETURNS_TEST_SQL_CONNECTION = "SalesManagement_T04_T10_$stamp"
    $fixtures.SALESMANAGEMENT_SALES_TEST_SQL_CONNECTION = "SalesManagement_T04_T09_$stamp"
    $fixtures.SALESMANAGEMENT_AUTH_TEST_SQL_CONNECTION = "SalesManagement_T04_AUTH_$stamp"
    $fixtures.SALESMANAGEMENT_TEST_SQL_CONNECTION = 'SalesManagement_T03_20261220_001'
    $fixtures.SALESMANAGEMENT_CATALOG_TEST_SQL_CONNECTION = 'SalesManagement_T04_T06_20261221'
    $fixtures.SALESMANAGEMENT_OPENING_TEST_SQL_CONNECTION = 'SalesManagement_T04_T07_20261221'
    $fixtures.SALESMANAGEMENT_PURCHASING_TEST_SQL_CONNECTION = 'SalesManagement_T04_T07_20261221'
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$results = Join-Path $root 'artifacts/test-results'
$null = [IO.Directory]::CreateDirectory($results)
$variables = @($fixtures.Keys) + @('SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD', 'Logging__EventLog__LogLevel__Default')
$prior = @{}
foreach ($variable in $variables) { $prior[$variable] = [Environment]::GetEnvironmentVariable($variable, 'Process') }

function Assert-T11Fixture([string]$Database) {
    if ($Database -cnotmatch '\ASalesManagement_T(?:03|04)_[A-Za-z0-9_]+\z') { throw 'Refusing a non-fixture database.' }
    $sql = @"
SET NOCOUNT ON;
IF DB_NAME() <> N'$Database' OR UPPER(CONVERT(nvarchar(128), SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI'
 OR NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE')
 THROW 51000, 'Unexpected SQL QA identity or encryption.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id=SCHEMA_ID('dbo')) <> 5
 THROW 51000, 'Unexpected fixture schema.', 1;
SELECT CONVERT(nvarchar(128), DB_NAME()) AS Fixture, net_transport, encrypt_option FROM sys.dm_exec_connections WHERE session_id=@@SPID;
"@
    & sqlcmd -S $server -d $Database -E -N -b -l 5 -t 20 -W -Q $sql |
        Tee-Object -FilePath (Join-Path $results "t11-tls-$stamp.log") -Append
    if ($LASTEXITCODE -ne 0) { throw "SQL TCP/TLS precheck failed for $Database. Tests NOT RUN." }
}

function Invoke-T11Tests([string]$Name,[string]$Filter,[int]$Minimum) {
    $trx = "t11-$Name-$stamp.trx"
    $path = Join-Path $results $trx
    $args = @('test','SalesManagement.Tests','-c','Release','--no-build','--no-restore','-m:1','-nr:false',
        '--logger',"trx;LogFileName=$trx",'--results-directory',$results)
    if ($Filter) { $args += @('--filter',$Filter) }
    & dotnet @args | ForEach-Object { Write-Host $_ }
    $code = $LASTEXITCODE
    if (-not (Test-Path -LiteralPath $path)) { throw "Missing $Name TRX (exit $code)." }
    [xml]$report = Get-Content -LiteralPath $path -Raw
    $counts = $report.TestRun.ResultSummary.Counters
    $rows = @($report.TestRun.Results.UnitTestResult)
    $total = [int]$counts.total
    Write-Host "$Name PASS $($counts.passed), FAIL $($counts.failed), SKIP $($counts.notExecuted), total $total. $path"
    if ($code -ne 0 -or $total -lt $Minimum -or $total -ne [int]$counts.passed -or
        $rows.Count -ne $total -or @($rows | Where-Object outcome -CNE 'Passed').Count) {
        throw "Acceptance failed for $Name."
    }
    $total
}

Push-Location $root
try {
    & dotnet build SalesManagement.sln -c Release -m:1 -nr:false |
        Tee-Object -FilePath (Join-Path $results "t11-release-$stamp.log")
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed. Tests NOT RUN.' }

    foreach ($database in $fixtures.Values | Select-Object -Unique) {
        if ($database.EndsWith($stamp,[StringComparison]::Ordinal)) {
            & (Join-Path $PSScriptRoot 'new-t04-auth-fixture.ps1') -Database $database
        }
        Assert-T11Fixture $database
    }
    foreach ($name in $fixtures.Keys) {
        $connection = "Server=$server;Database=$($fixtures[$name]);Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5"
        [Environment]::SetEnvironmentVariable($name, $connection, 'Process')
    }
    $env:SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD = [guid]::NewGuid().ToString('N') + 'Qa!7'
    $env:Logging__EventLog__LogLevel__Default = 'None'
    if ($DesktopOnly) {
        $null = Invoke-T11Tests 'desktop-sta' 'FullyQualifiedName~.T11' 26
        return
    }
    $focusedCount = Invoke-T11Tests 'payments' 'FullyQualifiedName~PaymentSqlAcceptanceTests' 13
    if (-not $SqlOnly) {
        $desktopCount = Invoke-T11Tests 'desktop-sta' 'FullyQualifiedName~.T11' 26
        $regressionFixture = 'SalesManagement_T04_T11_' + [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
        & (Join-Path $PSScriptRoot 'new-t04-auth-fixture.ps1') -Database $regressionFixture
        Assert-T11Fixture $regressionFixture
        $env:SALESMANAGEMENT_PAYMENTS_TEST_SQL_CONNECTION = "Server=$server;Database=$regressionFixture;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5"
        $null = Invoke-T11Tests 'regression' '' (164 + $focusedCount + $desktopCount)
    }
} finally {
    foreach ($variable in $variables) { [Environment]::SetEnvironmentVariable($variable, $prior[$variable], 'Process') }
    Pop-Location
}
