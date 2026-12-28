#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^SalesManagement_T04_AUTH_[0-9]{17}$')]
    [string]$AuthDatabase,
    [switch]$RunRegression,
    [switch]$ConsoleOnlyLogging,
    [ValidatePattern('^SalesManagement_T04_T(07|08)_[A-Za-z0-9_]+$')]
    [string]$PurchaseDatabase = 'SalesManagement_T04_T07_20261221'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$server = 'tcp:TUAN-VI\MSI'
$fixtures = [ordered]@{
    SALESMANAGEMENT_TEST_SQL_CONNECTION = 'SalesManagement_T03_20261220_001'
    SALESMANAGEMENT_AUTH_TEST_SQL_CONNECTION = $AuthDatabase
    SALESMANAGEMENT_CATALOG_TEST_SQL_CONNECTION = 'SalesManagement_T04_T06_20261221'
    SALESMANAGEMENT_OPENING_TEST_SQL_CONNECTION = 'SalesManagement_T04_T07_20261221'
    SALESMANAGEMENT_PURCHASING_TEST_SQL_CONNECTION = $PurchaseDatabase
}

# Metadata/seed checks are read-only. A failed connection, identity, schema or
# seed check stops the script before any test capable of writing is executed.
foreach ($database in ($fixtures.Values | Select-Object -Unique)) {
    if ($database -notmatch '^SalesManagement_T(03|04)_[A-Za-z0-9_]+$') {
        throw 'Refusing a non-fixture database.'
    }
    $seedCheck = if ($database.StartsWith('SalesManagement_T03_')) { '' } elseif ($database -eq $AuthDatabase) { @'
IF NOT ((NOT EXISTS (SELECT 1 FROM dbo.Stores) AND NOT EXISTS (SELECT 1 FROM dbo.Users)) OR
    ((SELECT COUNT(*) FROM dbo.Stores) = 1 AND
     (SELECT COUNT(*) FROM dbo.Users WHERE UsernameNormalized = N'T04-FIXTURE-ADMIN' AND IsActive = 1) = 1))
    THROW 51001, 'Auth fixture must be a fresh baseline or a previously bootstrapped test fixture.', 1;
SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.Users) THEN 'Previously bootstrapped' ELSE 'Fresh baseline' END AS auth_seed;
'@ } else { @'
IF (SELECT COUNT(*) FROM dbo.Stores) <> 1 OR
   (SELECT COUNT(*) FROM dbo.Users WHERE UsernameNormalized = N'T04-FIXTURE-ADMIN' AND IsActive = 1) <> 1
    THROW 51001, 'Fixture store or active admin seed missing.', 1;
SELECT HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'SELECT') AS db_select,
       HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'INSERT') AS db_insert,
       HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'UPDATE') AS db_update,
       HAS_PERMS_BY_NAME(DB_NAME(), 'DATABASE', 'DELETE') AS db_delete;
'@ }
    $sql = @"
SET NOCOUNT ON;
IF UPPER(CONVERT(nvarchar(128), SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI'
    THROW 51000, 'Unexpected SQL instance.', 1;
IF DB_NAME() <> N'$database' THROW 51000, 'Unexpected database.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id = @@SPID
               AND net_transport = 'TCP' AND encrypt_option = 'TRUE')
    THROW 51000, 'Expected encrypted TCP session.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID('dbo')) <> 5
    THROW 51000, 'Fixture schema count differs from baseline.', 1;
SELECT CONVERT(nvarchar(128), SERVERPROPERTY('ServerName')) AS instance_name,
       DB_NAME() AS fixture, net_transport, encrypt_option, auth_scheme
FROM sys.dm_exec_connections WHERE session_id = @@SPID;
$seedCheck
"@
    & sqlcmd -S $server -d $database -E -N -b -l 5 -Q $sql
    if ($LASTEXITCODE -ne 0) { throw "Read-only precheck failed for $database. No tests were started." }
}
Write-Output 'PASS: all requested fixture identities, TCP/TLS and baseline counts.'
if (-not $RunRegression) { return }

$secret = Read-Host 'New T04 fixture admin password (use the same chosen password on future runs)' -AsSecureString
$confirmation = $null
$variables = @($fixtures.Keys) + @('SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD', 'Logging__EventLog__LogLevel__Default')
$prior = @{}
foreach ($name in $variables) { $prior[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
Push-Location $root
try {
    $password = [Net.NetworkCredential]::new('', $secret).Password
    if ($password.Length -lt 12 -or $password.Length -gt 240 -or [string]::IsNullOrWhiteSpace($password)) { throw 'Fixture password must be 12–240 characters and not whitespace.' }
    $confirmation = Read-Host 'Confirm T04 fixture admin password' -AsSecureString
    if (-not [string]::Equals($password, [Net.NetworkCredential]::new('', $confirmation).Password, [StringComparison]::Ordinal)) { throw 'Passwords do not match; no tests were started.' }
    foreach ($name in $fixtures.Keys) {
        [Environment]::SetEnvironmentVariable($name, "Server=$server;Database=$($fixtures[$name]);Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5", 'Process')
    }
    $env:SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD = $password
    if ($ConsoleOnlyLogging) { $env:Logging__EventLog__LogLevel__Default = 'None' }
    & dotnet restore SalesManagement.sln --disable-parallel -m:1 -nr:false
    if ($LASTEXITCODE -ne 0) { throw 'Restore failed.' }
    & dotnet build SalesManagement.sln -c Release --no-restore -m:1 -nr:false
    if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
    $stamp = Get-Date -Format yyyyMMdd_HHmmss_fff
    function Invoke-VerifiedTests([string]$Project, [string]$FileName, [string]$Filter, [string]$RequiredTest = '') {
        $path = Join-Path 'artifacts/test-results' $FileName
        if (Test-Path -LiteralPath $path) { throw "Refusing to overwrite $path." }
        $arguments = @('test', $Project, '-c', 'Release', '--no-build', '--no-restore', '-m:1', '-nr:false', '--logger', "trx;LogFileName=$FileName", '--results-directory', 'artifacts/test-results')
        if ($Filter) { $arguments += @('--filter', $Filter) }
        & dotnet @arguments
        $exit = $LASTEXITCODE
        if ($exit -ne 0) { throw "Tests failed (exit $exit); inspect $path. Later stages were not started." }
        [xml]$result = Get-Content -LiteralPath $path -Raw
        $rows = @($result.TestRun.Results.UnitTestResult)
        if ([int]$result.TestRun.ResultSummary.Counters.total -eq 0 -or @($rows | Where-Object outcome -ne 'Passed').Count -ne 0) {
            throw "Tests skipped or did not pass; inspect $path."
        }
        if ($RequiredTest -and -not ($rows | Where-Object { $_.testName -like "*$RequiredTest*" -and $_.outcome -eq 'Passed' })) {
            throw "Required SQL test was not executed: $RequiredTest. Inspect $path."
        }
        Write-Output "PASS: $path"
    }
    $authTest = 'AuthAndAdministrationUseSqlServerPermissionsAndSessionState'
    Invoke-VerifiedTests 'SalesManagement.Tests' "t04-auth-$stamp.trx" 'FullyQualifiedName~AuthAdministrationTests' $authTest
    Invoke-VerifiedTests 'SalesManagement.Tests' "t08-verified-purchase-$stamp.trx" 'FullyQualifiedName~PurchasingSqlTests' 'PurchaseTst05PostsAtomicallyAndIdempotently'
    Invoke-VerifiedTests 'SalesManagement.sln' "t08-verified-final-$stamp.trx" '' $authTest
    Write-Output 'PASS: isolated auth, SQL purchase tests and full regression. HTTPS and physical Desktop acceptance remain separate.'
} finally {
    foreach ($name in $variables) { [Environment]::SetEnvironmentVariable($name, $prior[$name], 'Process') }
    $password = $null
    $secret.Dispose()
    if ($confirmation) { $confirmation.Dispose() }
    Pop-Location
}
