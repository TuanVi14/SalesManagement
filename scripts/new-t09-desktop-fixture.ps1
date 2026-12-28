#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('^SalesManagement_T04_T(?:09|10)_[0-9]{17}$')]
    [string]$Database,
    [ValidateSet('T09', 'T10')][string]$QaSuite = 'T09',
    [SecureString]$AdminPassword
)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Windows is required.' }
$suite = $QaSuite.ToUpperInvariant()
if ($Database -cnotmatch "\ASalesManagement_T04_${suite}_[0-9]{17}\z") {
    throw 'Fixture database must match the selected QA suite.'
}
$suitePath = $suite.ToLowerInvariant()
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$testAssembly = Join-Path $root 'SalesManagement.Tests/bin/Release/net10.0-windows/SalesManagement.Tests.dll'
if (-not (Test-Path -LiteralPath $testAssembly -PathType Leaf)) { throw 'Build SalesManagement.sln in Release first.' }

$secret = if ($AdminPassword) { $AdminPassword.Copy() } else {
    Read-Host 'Choose a QA-only admin password (12 to 240 characters)' -AsSecureString
}
$confirm = if ($AdminPassword) { $AdminPassword.Copy() } else {
    Read-Host 'Confirm the QA-only password' -AsSecureString
}
$variables = @('SALESMANAGEMENT_AUTH_TEST_SQL_CONNECTION', 'SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD', 'Logging__EventLog__LogLevel__Default')
$prior = @{}
foreach ($name in $variables) { $prior[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
try {
    $password = [Net.NetworkCredential]::new('', $secret).Password
    if ($password.Length -lt 12 -or $password.Length -gt 240 -or [string]::IsNullOrWhiteSpace($password) -or
        -not [string]::Equals($password, [Net.NetworkCredential]::new('', $confirm).Password, [StringComparison]::Ordinal)) {
        throw 'Invalid password or confirmation. No database created.'
    }
    & (Join-Path $PSScriptRoot 'new-t04-auth-fixture.ps1') -Database $Database
    $env:SALESMANAGEMENT_AUTH_TEST_SQL_CONNECTION = "Server=tcp:TUAN-VI\MSI;Database=$Database;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5"
    $env:SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD = $password
    $env:Logging__EventLog__LogLevel__Default = 'None'

    $results = Join-Path $root 'artifacts/test-results'
    $null = [IO.Directory]::CreateDirectory($results)
    $file = "$suitePath-desktop-auth-$Database.trx"
    $trx = Join-Path $results $file
    if (Test-Path -LiteralPath $trx) { throw 'Auth evidence already exists.' }
    $arguments = @('test', $testAssembly, '--filter', 'FullyQualifiedName~AuthAndAdministrationUseSqlServerPermissionsAndSessionState',
        '--logger', "trx;LogFileName=$file", '--results-directory', $results)
    & dotnet @arguments
    if ($LASTEXITCODE -ne 0) { throw 'QA admin bootstrap failed.' }
    [xml]$report = Get-Content -LiteralPath $trx -Raw
    $rows = @($report.TestRun.Results.UnitTestResult)
    if ($rows.Count -ne 1 -or $rows[0].outcome -ne 'Passed') { throw 'QA admin bootstrap did not execute and pass.' }
    Write-Host "Ready: $Database. Login: t04-fixture-admin. Evidence: $trx"
} finally {
    foreach ($name in $variables) { [Environment]::SetEnvironmentVariable($name, $prior[$name], 'Process') }
    $password = $null
    $secret.Dispose()
    $confirm.Dispose()
}
