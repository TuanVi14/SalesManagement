#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)]
    [ValidatePattern('\ASalesManagement_T04_(?:AUTH|T09|T10|T11)_[0-9]{17}\z')]
    [string]$Database
)

$ErrorActionPreference = 'Stop'
$server = 'tcp:TUAN-VI\MSI'
$baseline = Join-Path $PSScriptRoot '..\SalesManagement.sql'
$source = (Get-Content -LiteralPath $baseline -Raw -Encoding utf8).Replace("`r`n", "`n")

# Never run the original database-selection / creation prefix. Extract only
# the known schema body and replace its explicit database-name guard.
$prefix = @'
USE [master];
GO
IF DB_ID(N'SalesManagement') IS NULL
    EXEC(N'CREATE DATABASE [SalesManagement]');
GO
USE [SalesManagement];
GO
'@
$prefix = $prefix.Replace("`r`n", "`n")
$start = $source.IndexOf($prefix, [StringComparison]::Ordinal)
if ($start -lt 0 -or $source.LastIndexOf($prefix, [StringComparison]::Ordinal) -ne $start) {
    throw 'Unexpected baseline database-selection prefix. No database created.'
}
$schema = $source.Substring($start + $prefix.Length)
$guard = "IF DB_NAME() <> N'SalesManagement'"
if ([regex]::Matches($schema, [regex]::Escape($guard)).Count -ne 1 -or
    $schema -match '(?im)^\s*USE\s+' -or $schema -match '(?i)\b(?:CREATE|ALTER|DROP)\s+DATABASE\b') {
    throw 'Unexpected baseline database commands. No database created.'
}
$schema = $schema.Replace($guard, "IF DB_NAME() <> N'$Database'")

$identityGuard = @"
SET NOCOUNT ON;
IF UPPER(CONVERT(nvarchar(128), SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI'
    THROW 51000, 'Unexpected SQL instance.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id = @@SPID
               AND net_transport = 'TCP' AND encrypt_option = 'TRUE')
    THROW 51000, 'Expected verified encrypted TCP session.', 1;
"@
$create = @"
$identityGuard
IF DB_NAME() <> N'master' THROW 51000, 'Expected master for database creation.', 1;
IF DB_ID(N'$Database') IS NOT NULL THROW 51000, 'Fixture already exists; choose a new name.', 1;
EXEC(N'CREATE DATABASE [$Database]');
"@

# Temp file contains DDL only, no secret or business data. Fail closed on
# existing database, TLS/identity mismatch, SQL errors or unexpected schema.
$folder = [IO.Directory]::CreateTempSubdirectory('sm-t04-auth-')
$file = Join-Path $folder.FullName 'schema.sql'
try {
    $schemaGuard = @"
$identityGuard
IF DB_NAME() <> N'$Database' THROW 51000, 'Unexpected fixture database.', 1;
IF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)
    THROW 51000, 'Fixture is not empty.', 1;
"@
    [IO.File]::WriteAllText($file, $schemaGuard + "`n" + $schema, [Text.UTF8Encoding]::new($true))
    & sqlcmd -S $server -d master -E -N -b -l 5 -Q $create
    if ($LASTEXITCODE -ne 0) { throw 'Fixture creation failed. No schema command was started.' }
    & sqlcmd -S $server -d $Database -E -N -I -b -l 5 -f 65001 -i $file
    if ($LASTEXITCODE -ne 0) { throw "Schema bootstrap failed. Fixture $Database is preserved; do not reuse it without inspection." }
    $verify = @"
$identityGuard
IF DB_NAME() <> N'$Database' THROW 51000, 'Unexpected fixture database.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id = SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id = SCHEMA_ID('dbo')) <> 5 OR
   (SELECT COUNT(*) FROM dbo.Roles) <> 3 OR
   (SELECT COUNT(*) FROM dbo.Permissions) <> 21 OR
   (SELECT COUNT(*) FROM dbo.RolePermissions) <> 31 OR
   (SELECT COUNT(*) FROM dbo.Units) <> 15 OR
   EXISTS (SELECT 1 FROM dbo.Users) OR EXISTS (SELECT 1 FROM dbo.Stores)
    THROW 51000, 'Unexpected fresh baseline schema/seed.', 1;
SELECT DB_NAME() AS fixture, '35 tables / 5 views / empty Users and Stores' AS baseline_check;
"@
    & sqlcmd -S $server -d $Database -E -N -b -l 5 -Q $verify
    if ($LASTEXITCODE -ne 0) { throw "Fixture $Database could not be verified; do not run tests against it." }
    Write-Output "PASS: new empty test fixture $Database. The selected integration test suite will bootstrap its users and store."
} finally {
    if ([IO.File]::Exists($file)) { [IO.File]::Delete($file) }
    $folder.Delete()
}
