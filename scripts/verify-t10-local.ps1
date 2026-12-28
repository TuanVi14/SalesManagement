#Requires -Version 7.4
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) { throw 'Run this verifier on Windows.' }
$server = 'tcp:TUAN-VI\MSI'
$stamp = [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
$returnDatabase = "SalesManagement_T04_T10_$stamp"
$authDatabase = "SalesManagement_T04_AUTH_$stamp"
$saleDatabase = "SalesManagement_T04_T09_$stamp"
$fixtures = [ordered]@{
    SALESMANAGEMENT_RETURNS_TEST_SQL_CONNECTION = $returnDatabase
    SALESMANAGEMENT_SALES_TEST_SQL_CONNECTION = $saleDatabase
    SALESMANAGEMENT_AUTH_TEST_SQL_CONNECTION = $authDatabase
    SALESMANAGEMENT_TEST_SQL_CONNECTION = 'SalesManagement_T03_20261220_001'
    SALESMANAGEMENT_CATALOG_TEST_SQL_CONNECTION = 'SalesManagement_T04_T06_20261221'
    SALESMANAGEMENT_OPENING_TEST_SQL_CONNECTION = 'SalesManagement_T04_T07_20261221'
    SALESMANAGEMENT_PURCHASING_TEST_SQL_CONNECTION = 'SalesManagement_T04_T07_20261221'
}
$variables = @($fixtures.Keys) + @('SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD', 'Logging__EventLog__LogLevel__Default')
$prior = @{}
foreach ($variable in $variables) {
    $prior[$variable] = [Environment]::GetEnvironmentVariable($variable, 'Process')
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$results = Join-Path $root 'artifacts/test-results'
$null = [IO.Directory]::CreateDirectory($results)

function Test-Fixture([string]$Database, [bool]$ExpectSeed) {
    if ($Database -cnotmatch '^SalesManagement_T(?:03|04)_[A-Za-z0-9_]+$') {
        throw 'Refusing a non-fixture database.'
    }
    $seed = if ($ExpectSeed) { @'
IF (SELECT COUNT(*) FROM dbo.Stores) <> 1 OR NOT EXISTS
   (SELECT 1 FROM dbo.Users WHERE UsernameNormalized = N'T04-FIXTURE-ADMIN' AND IsActive = 1)
    THROW 51000, 'Expected the seeded QA store and user.', 1;
'@ }
    $sql = @"
SET NOCOUNT ON;
IF UPPER(CONVERT(nvarchar(128), SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI' OR DB_NAME() <> N'$Database'
    THROW 51000, 'Unexpected fixture identity.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id = @@SPID AND net_transport = 'TCP' AND encrypt_option = 'TRUE')
    THROW 51000, 'Expected encrypted TCP session.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID('dbo')) <> 5
    THROW 51000, 'Unexpected fixture schema.', 1;
$seed
SELECT DB_NAME() AS fixture, net_transport, encrypt_option FROM sys.dm_exec_connections WHERE session_id = @@SPID;
"@
    & sqlcmd -S $server -d $Database -E -N -b -l 5 -Q $sql |
        Tee-Object -FilePath (Join-Path $results "t10-tls-$stamp.log") -Append
    if ($LASTEXITCODE -ne 0) { throw "BLOCKED: SQL TCP/TLS precheck for $Database. Tests NOT RUN." }
}

function Invoke-VerifiedTests([string]$Name, [string]$Filter, [string[]]$Required) {
    $trx = "t10-$Name-$stamp.trx"
    $path = Join-Path $results $trx
    $arguments = @('test', 'SalesManagement.Tests', '-c', 'Release', '--no-build', '--no-restore', '-m:1', '-nr:false',
        '--logger', "trx;LogFileName=$trx", '--results-directory', $results)
    if ($Filter) { $arguments += @('--filter', $Filter) }
    & dotnet @arguments
    $exit = $LASTEXITCODE
    if (-not (Test-Path -LiteralPath $path)) { throw "BLOCKED: no TRX for $Name (exit $exit)." }
    [xml]$report = Get-Content -LiteralPath $path -Raw
    $rows = @($report.TestRun.Results.UnitTestResult)
    $counts = $report.TestRun.ResultSummary.Counters
    $total = [int]$counts.total
    $passed = [int]$counts.passed
    Write-Output "$Name PASS $passed, FAIL $($counts.failed), SKIP $($counts.notExecuted), total $total. TRX $path"
    if ($exit -ne 0 -or $total -eq 0 -or $rows.Count -ne $total -or $passed -ne $total -or
        @($rows | Where-Object outcome -ne 'Passed').Count) { throw "Acceptance failed for $Name." }
    foreach ($test in $Required) {
        if (-not ($rows | Where-Object testName -Like "*$test*")) { throw "NOT RUN: required test $test." }
    }
}

Push-Location $root
try {
    & dotnet build SalesManagement.sln -c Release -m:1 -nr:false |
        Tee-Object -FilePath (Join-Path $results "t10-release-$stamp.log")
    if ($LASTEXITCODE -ne 0) { throw 'FAIL: Release build. Tests NOT RUN.' }

    Test-Fixture $fixtures.SALESMANAGEMENT_TEST_SQL_CONNECTION $false
    Test-Fixture $fixtures.SALESMANAGEMENT_CATALOG_TEST_SQL_CONNECTION $true
    Test-Fixture $fixtures.SALESMANAGEMENT_OPENING_TEST_SQL_CONNECTION $true
    foreach ($database in @($returnDatabase, $authDatabase, $saleDatabase)) {
        & (Join-Path $PSScriptRoot 'new-t04-auth-fixture.ps1') -Database $database
        Test-Fixture $database $false
    }
    foreach ($name in $fixtures.Keys) {
        $connection = "Server=$server;Database=$($fixtures[$name]);Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5"
        [Environment]::SetEnvironmentVariable($name, $connection, 'Process')
    }
    $env:SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
    $env:Logging__EventLog__LogLevel__Default = 'None'
    $requiredReturnTests = @(
        'DesktopPreviewUsesServerAmountsWithoutCreatingADraftAndListFiltersAreInclusive',
        'Tst11PostsHistoricalSaleReturnAndReconcilesAllLedgers',
        'Tst12PostsPurchaseReturnAtCurrentAverageWithSeparateVariance',
        'MultipleReturnsUseHistoricalPackDiscountPromotionAndRemainder',
        'JwtEnforcesTypePermissionExtraCashRightsStaleVersionAndCostRedaction',
        'ConcurrentReturnsCannotConsumeSameOriginalQuantity',
        'PurchaseReturnCompetesWithSaleForTheSameStock',
        'Tst29SaleRefundCompetesWithPurchaseCashDisbursement',
        'InsufficientRefundCashLeavesArStockAndDraftUntouched',
        'PostingFaultsRollBackLedgersCountersAndIdempotencyBeforeRetry',
        'LostCommitResponseCanBeLookedUpAndReplayedWithoutNewEffects'
    )
    Invoke-VerifiedTests 'returns' 'FullyQualifiedName~ReturnSql' $requiredReturnTests
    Invoke-VerifiedTests 'regression' '' ($requiredReturnTests + 'AuthAndAdministrationUseSqlServerPermissionsAndSessionState')
} finally {
    foreach ($variable in $variables) { [Environment]::SetEnvironmentVariable($variable, $prior[$variable], 'Process') }
    Pop-Location
}
