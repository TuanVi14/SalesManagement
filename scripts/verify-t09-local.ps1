#Requires -Version 7.4
[CmdletBinding()]
param(
    [ValidatePattern('^SalesManagement_T04_T09_[0-9]{17}$')]
    [string]$Database = ('SalesManagement_T04_T09_' + [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')),
    [switch]$UseExistingFixture
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) { throw 'Run this verifier on Windows.' }
$server = 'tcp:TUAN-VI\MSI'
$connectionVariable = 'SALESMANAGEMENT_SALES_TEST_SQL_CONNECTION'
$loggingVariable = 'Logging__EventLog__LogLevel__Default'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$results = Join-Path $root 'artifacts/test-results'
$stamp = [datetime]::UtcNow.ToString('yyyyMMdd_HHmmss_fff') + '_' + [guid]::NewGuid().ToString('N')
$name = "t09-sales-sql-$stamp.trx"
$priorConnection = [Environment]::GetEnvironmentVariable($connectionVariable, 'Process')
$priorLogging = [Environment]::GetEnvironmentVariable($loggingVariable, 'Process')

Push-Location $root
try {
    & dotnet restore SalesManagement.sln --disable-parallel -m:1 -nr:false
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    & dotnet build SalesManagement.sln -c Release --no-restore -m:1 -nr:false
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }

    if (-not $UseExistingFixture) {
        & (Join-Path $PSScriptRoot 'new-t04-auth-fixture.ps1') -Database $Database
    }
    $sql = @"
SET NOCOUNT ON;
IF UPPER(CONVERT(nvarchar(128), SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI' OR DB_NAME() <> N'$Database'
    THROW 51000, 'Unexpected SQL fixture identity.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id = @@SPID AND net_transport = 'TCP' AND encrypt_option = 'TRUE')
    THROW 51000, 'Expected encrypted TCP session.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID('dbo')) <> 5 OR
   (SELECT COUNT(*) FROM dbo.Stores) > 1
    THROW 51000, 'Unexpected fixture schema or seed.', 1;
SELECT DB_NAME() AS fixture, net_transport, encrypt_option FROM sys.dm_exec_connections WHERE session_id = @@SPID;
"@
    & sqlcmd -S $server -d $Database -E -N -b -l 5 -Q $sql
    if ($LASTEXITCODE -ne 0) { throw 'Read-only TLS fixture precheck failed. Sales tests were not started.' }

    $connection = "Server=$server;Database=$Database;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5"
    [Environment]::SetEnvironmentVariable($connectionVariable, $connection, 'Process')
    [Environment]::SetEnvironmentVariable($loggingVariable, 'None', 'Process')
    $null = [IO.Directory]::CreateDirectory($results)
    $trx = Join-Path $results $name
    if (Test-Path -LiteralPath $trx) { throw "Refusing to overwrite $trx." }
    & dotnet test SalesManagement.Tests -c Release --no-build --no-restore -m:1 -nr:false `
        --filter 'FullyQualifiedName~SalesSqlTests' --logger "trx;LogFileName=$name" --results-directory $results
    if ($LASTEXITCODE -ne 0) { throw "T09 SQL tests failed. See $trx." }

    [xml]$report = Get-Content -LiteralPath $trx -Raw
    $counts = $report.TestRun.ResultSummary.Counters
    $total = [int]$counts.total
    $passed = [int]$counts.passed
    $rows = @($report.TestRun.Results.UnitTestResult)
    if ($total -eq 0 -or $passed -ne $total -or $rows.Count -ne $total -or @($rows | Where-Object outcome -ne 'Passed').Count) {
        throw "T09 SQL tests did not all execute and pass. See $trx."
    }
    Write-Output "PASS: $passed/$total T09 SQL tests on $Database. Evidence: $trx"
} finally {
    [Environment]::SetEnvironmentVariable($connectionVariable, $priorConnection, 'Process')
    [Environment]::SetEnvironmentVariable($loggingVariable, $priorLogging, 'Process')
    Pop-Location
}
