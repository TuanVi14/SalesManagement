#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][uri]$ApiUrl,
    [ValidateSet('SalesManagement_T04_AUTH_20261221203207642')]
    [string]$Database = 'SalesManagement_T04_AUTH_20261221203207642',
    [securestring]$AdminPassword,
    [switch]$DiagnoseBinding
)

$ErrorActionPreference = 'Stop'
$VerbosePreference = 'SilentlyContinue'
$DebugPreference = 'SilentlyContinue'
$ProgressPreference = 'SilentlyContinue'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) { throw 'Windows is required.' }
if ($ApiUrl.OriginalString -notmatch '^https://localhost:[0-9]+/?$' -or $ApiUrl.Port -lt 1) {
    throw 'Supply the HTTPS localhost URL printed by start-t08-desktop-local.ps1.'
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$base = $ApiUrl.GetLeftPart([UriPartial]::Authority)
$server = 'tcp:TUAN-VI\MSI'
$adminName = 't04-fixture-admin'
$run = [datetime]::UtcNow.ToString('yyyyMMdd_HHmmss_fff') + '_' + [guid]::NewGuid().ToString('N')
$qaName = 'QA08-REVOCATION-' + $run.ToUpperInvariant()
$expected = [ordered]@{
    HealthLive = 200; HealthReady = 200; AdminLogin = 200; AdminProfile = 200
    CreateQa = 201; QaTemporaryLogin = 200; QaChangePassword = 204; QaLogin = 200
    QaReadBefore = 200; InspectQa = 200; DisableQa = 200; QaReadAfter = 401
    QaRefreshAfter = 401; AdminReadAfter = 200; AdminProfileAfter = 200; RecoveryAdminLogin = 200
    CleanupInspectQa = 200; CleanupDisableQa = 200
}
$steps = [ordered]@{}
foreach ($key in $expected.Keys) {
    $steps[$key] = [ordered]@{ Expected = $expected[$key]; Actual = $null; RequestedAtUtc = $null; Status = 'NOT RUN' }
}
$checks = [ordered]@{
    ApiFixtureBinding = 'NOT RUN'; SqlBefore = 'NOT RUN'; SqlAfter = 'NOT RUN'
    QaIdentity = 'NOT RUN'; AccessStillValid = 'NOT RUN'; RefreshStillValid = 'NOT RUN'
    Cleanup = 'NOT RUN'; BusinessUnchanged = 'NOT RUN'
}
$evidence = [ordered]@{
    RunId = $run; StartedAtUtc = [datetimeoffset]::UtcNow.ToString('o'); Fixture = $Database
    ApiUrl = $base; QaId = $null; QaUsername = $qaName; Http = $steps; Checks = $checks
    AccessUnexpiredAtDisable = $null; AccessUnexpiredAfterProbe = $null; RefreshUnexpiredAfterProbe = $null
    AccessRevoked = $null; RefreshRevoked = $null; AdminStillActive = $null
    BusinessBefore = $null; BusinessAfter = $null; MainFailureStage = $null; CleanupFailureStage = $null
    BindingFailure = $null
    Passed = $false
}

function Stop-BindingCheck([string]$Code, [string]$Message) {
    $evidence.BindingFailure = [ordered]@{ Code = $Code; Message = $Message }
    throw "QA API binding failed ($Code). $Message"
}

function Get-BoundApiIdentity {
    try {
        $listeners = @(Get-NetTCPConnection -LocalPort $ApiUrl.Port -State Listen -ErrorAction Stop)
    }
    catch {
        if ($_.CategoryInfo.Category -eq 'ObjectNotFound') {
            Stop-BindingCheck 'ListenerMissing' 'No listening TCP socket was found on the requested port.'
        }
        Stop-BindingCheck 'ListenerQueryFailed' 'Could not read local TCP listeners.'
    }
    if ($listeners.Count -eq 0) {
        Stop-BindingCheck 'ListenerMissing' 'No listening TCP socket was found on the requested port.'
    }
    if ($listeners.Count -ne 1) {
        Stop-BindingCheck 'ListenerCountMismatch' 'Expected exactly one TCP listener on the requested port.'
    }
    if ($listeners[0].LocalAddress -ne '127.0.0.1') {
        Stop-BindingCheck 'ListenerAddressMismatch' 'Expected an IPv4 loopback-only listener.'
    }
    $owner = $listeners[0].OwningProcess
    if ($owner -le 0) {
        Stop-BindingCheck 'ListenerOwnerMissing' 'The TCP listener has no usable process ID.'
    }
    try { $process = Get-CimInstance Win32_Process -Filter "ProcessId = $owner" -ErrorAction Stop }
    catch { Stop-BindingCheck 'ProcessQueryFailed' 'Could not read metadata for the listener process.' }
    if (-not $process -or $process.ProcessId -ne $owner) {
        Stop-BindingCheck 'ProcessMissing' 'The listener process could not be identified.'
    }
    $published = Join-Path $root 'artifacts/publish/t08/api/SalesManagement.Api.exe'
    if ($process.ExecutablePath -ne $published) {
        Stop-BindingCheck 'ExecutableMismatch' 'The listener executable is unavailable or differs from the QA publish.'
    }
    if ($process.CommandLine -notmatch '^(?:"[^"]+"|\S+)\s+--environment\s+Deployment\s+--DeploymentConfig\s+(?:"([^"]+)"|(\S+))\s*$') {
        Stop-BindingCheck 'CommandLineMismatch' 'The process arguments are unavailable or differ from the QA launcher.'
    }
    $path = if ($Matches[1]) { $Matches[1] } else { $Matches[2] }
    $parent = [IO.Path]::GetDirectoryName($path)
    if (-not [IO.Path]::IsPathFullyQualified($path) -or [IO.Path]::GetFileName($path) -ne 'api.json') {
        Stop-BindingCheck 'ConfigPathMismatch' 'Expected the absolute path of the launcher configuration.'
    }
    if ([IO.Path]::GetFileName($parent) -notlike 'salesmanagement-t08-desktop-*' -or
        [IO.Path]::GetDirectoryName($parent) -ne ([IO.Path]::GetTempPath().TrimEnd('\', '/'))) {
        Stop-BindingCheck 'TempDirectoryMismatch' 'The configuration is outside the expected launcher directory in TEMP.'
    }
    if ($process.CreationDate -isnot [datetime]) {
        Stop-BindingCheck 'ProcessStartTimeMissing' 'The process creation time is unavailable.'
    }
    try {
        $file = Get-Item -LiteralPath $path -ErrorAction Stop
        $bytes = [IO.File]::ReadAllBytes($path)
        $modifiedAt = [IO.File]::GetLastWriteTimeUtc($path)
    }
    catch { Stop-BindingCheck 'ConfigReadFailed' 'Could not read the launcher configuration or its timestamp.' }
    if ($file.LastWriteTimeUtc -gt $process.CreationDate.ToUniversalTime() -or
        $modifiedAt -gt $process.CreationDate.ToUniversalTime()) {
        Stop-BindingCheck 'ConfigModifiedAfterStartup' 'The configuration was modified after the API process started.'
    }
    try { $config = [Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json -AsHashtable }
    catch { Stop-BindingCheck 'ConfigJsonInvalid' 'The launcher configuration could not be parsed.' }
    if ([string]::IsNullOrWhiteSpace($config.ConnectionStrings.SalesManagement)) {
        Stop-BindingCheck 'SqlConfigMissing' 'The launcher SQL setting is missing.'
    }
    try {
        $settings = [System.Data.Common.DbConnectionStringBuilder]::new()
        # Explicit setter avoids PowerShell treating the assignment as a dictionary entry.
        $settings.set_ConnectionString($config.ConnectionStrings.SalesManagement)
    }
    catch { Stop-BindingCheck 'SqlConfigInvalid' 'The launcher SQL setting could not be parsed.' }
    if ($settings['Server'] -ne $server) {
        Stop-BindingCheck 'SqlServerMismatch' 'The SQL server differs from the expected QA instance.'
    }
    if ($settings['Database'] -ne $Database) {
        Stop-BindingCheck 'SqlDatabaseMismatch' 'The database differs from the approved QA fixture.'
    }
    if ($settings['Integrated Security'] -ne 'True') {
        Stop-BindingCheck 'SqlIntegratedSecurityMismatch' 'SQL Integrated Security must be enabled.'
    }
    if ($settings['Encrypt'] -ne 'True') {
        Stop-BindingCheck 'SqlEncryptionMismatch' 'SQL encryption must be enabled.'
    }
    if ($settings['TrustServerCertificate'] -ne 'False') {
        Stop-BindingCheck 'SqlCertificateValidationMismatch' 'SQL certificate validation must be enabled.'
    }
    if ($config.AllowedHosts -ne 'localhost') {
        Stop-BindingCheck 'AllowedHostsMismatch' 'AllowedHosts must be localhost.'
    }
    if ($config.Kestrel.Endpoints.Count -ne 1 -or
        $config.Kestrel.Endpoints.Lan.Url -ne "https://127.0.0.1:$($ApiUrl.Port)") {
        Stop-BindingCheck 'KestrelEndpointMismatch' 'Expected one HTTPS endpoint on the requested IPv4 loopback port.'
    }
    $allowInvalid = $config.Kestrel.Certificates.Default.AllowInvalid
    if ($allowInvalid -isnot [bool] -or $allowInvalid) {
        Stop-BindingCheck 'KestrelCertificateMismatch' 'Kestrel configuration must explicitly reject invalid certificates.'
    }
    return "$owner/$($process.CreationDate)/$([Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($bytes)))"
}

function Assert-BoundApi {
    if ((Get-BoundApiIdentity) -cne $boundApi) {
        Stop-BindingCheck 'BindingChanged' 'The verified listener process or its configuration changed.'
    }
}

if ($DiagnoseBinding) {
    $bindingStatus = 'FAIL'
    try {
        $null = Get-BoundApiIdentity
        $bindingStatus = 'PASS'
    }
    catch {
        if (-not $evidence.BindingFailure) {
            $evidence.BindingFailure = @{ Code = 'BindingCheckFailed'; Message = 'An unexpected binding check error occurred.' }
        }
    }
    [ordered]@{
        Mode = 'BindingOnly'; ApiUrl = $base; Fixture = $Database
        ApiFixtureBinding = $bindingStatus; BindingFailure = $evidence.BindingFailure
        Http = 'NOT RUN'; Sql = 'NOT RUN'
    } | ConvertTo-Json -Depth 3
    if ($bindingStatus -eq 'FAIL') { throw "QA API binding diagnostic failed ($($evidence.BindingFailure.Code))." }
    return
}

# This batch is prepended to every SQL read, including lost-response recovery.
$sqlGuard = @"
SET NOCOUNT ON;
SET LOCK_TIMEOUT 5000;
IF UPPER(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI' OR DB_NAME() <> N'$Database'
    THROW 51000, 'Unexpected fixture identity.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE')
    THROW 51000, 'Encrypted TCP required.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id=SCHEMA_ID('dbo')) <> 5 OR
   (SELECT COUNT(*) FROM dbo.Stores) <> 1 OR
   (SELECT COUNT(*) FROM dbo.Users WHERE UsernameNormalized=N'T04-FIXTURE-ADMIN' AND IsActive=1 AND MustChangePassword=0) <> 1
    THROW 51000, 'QA schema or fixture admin mismatch.', 1;
"@

function Invoke-GuardedSqlRead([string]$Query) {
    $rows = & $sqlcmd -S $server -d $Database -E -N -b -l 5 -t 20 -h -1 -W -Q "$sqlGuard`n$Query" 2>$null
    if ($LASTEXITCODE -ne 0) { throw 'Guarded read-only SQL query failed.' }
    $rows | Where-Object { -not [string]::IsNullOrWhiteSpace($_) }
}

function Get-BusinessSnapshot {
    $tables = @(
        'Documents', 'DocumentLines', 'DocumentCounters', 'Payments', 'PaymentAllocations',
        'StockBalances', 'StockMovements', 'DebtItems', 'DebtMovements', 'CashBalances', 'CashMovements',
        'Products', 'IdempotencyRequests'
    )
    $values = ($tables | ForEach-Object { "(N'$_')" }) -join ','
    $rows = @(Invoke-GuardedSqlRead @"
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRAN;
DECLARE @name sysname, @objectId int, @keys nvarchar(max), @query nvarchar(max);
DECLARE snapshot_tables CURSOR LOCAL FAST_FORWARD FOR SELECT name FROM (VALUES $values) AS t(name);
OPEN snapshot_tables;
FETCH NEXT FROM snapshot_tables INTO @name;
WHILE @@FETCH_STATUS = 0
BEGIN
    SET @objectId = OBJECT_ID(N'dbo.' + QUOTENAME(@name), 'U');
    SELECT @keys=STRING_AGG(CONVERT(nvarchar(max), QUOTENAME(c.name)), ',') WITHIN GROUP (ORDER BY ic.key_ordinal)
      FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id
      JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
      WHERE i.object_id=@objectId AND i.is_primary_key=1 AND ic.key_ordinal>0;
    IF @keys IS NULL THROW 51000, 'Snapshot table or primary key missing.', 1;
    SET @query=N'SELECT CONCAT(@name, '':'', COUNT_BIG(*), '':'',
        CONVERT(varchar(64), HASHBYTES(''SHA2_256'', COALESCE(CONVERT(nvarchar(max), (
            SELECT * FROM dbo.' + QUOTENAME(@name) + N' ORDER BY ' + @keys +
        N' FOR JSON PATH, INCLUDE_NULL_VALUES)), N''[]'')), 2)) FROM dbo.' + QUOTENAME(@name);
    EXEC sys.sp_executesql @query, N'@name sysname', @name=@name;
    FETCH NEXT FROM snapshot_tables INTO @name;
END;
CLOSE snapshot_tables;
DEALLOCATE snapshot_tables;
COMMIT;
"@)
    $snapshot = [ordered]@{}
    foreach ($row in ($rows | Sort-Object)) {
        if ($row -notmatch '^([A-Za-z]+):([0-9]+):([0-9A-F]{64})$' -or
            $Matches[1] -notin $tables -or $snapshot.Contains($Matches[1])) {
            throw 'Invalid snapshot output.'
        }
        $snapshot[$Matches[1]] = [ordered]@{ Rows = [long]$Matches[2]; Sha256 = $Matches[3] }
    }
    if ($snapshot.Count -ne $tables.Count) { throw 'Incomplete business snapshot.' }
    return $snapshot
}

function Get-QaFromSql {
    $rows = @(Invoke-GuardedSqlRead @"
SELECT CONCAT('qa:', Id, ':', CONVERT(int,IsActive))
FROM dbo.Users WHERE UsernameNormalized=N'$qaName';
"@)
    if ($rows.Count -eq 0) { return $null }
    if ($rows.Count -ne 1 -or $rows[0] -notmatch '^qa:([0-9]+):([01])$' -or [long]$Matches[1] -le 20) {
        throw 'QA identity SQL mismatch.'
    }
    return @{ Id = [long]$Matches[1]; Active = $Matches[2] -eq '1' }
}

function Invoke-Probe([string]$Name, [string]$Method, [string]$Path, [string]$Token, [hashtable]$Body) {
    $step = $steps[$Name]
    $step.RequestedAtUtc = [datetimeoffset]::UtcNow.ToString('o')
    $step.Status = 'FAIL'
    try {
        $request = @{
            Uri = "$base$Path"; Method = $Method; TimeoutSec = 10; NoProxy = $true
            MaximumRedirection = 0; SkipHttpErrorCheck = $true; ErrorAction = 'Stop'
        }
        if ($Token) { $request.Headers = @{ Authorization = "Bearer $Token" } }
        if ($null -ne $Body) {
            $request.ContentType = 'application/json'
            $request.Body = ConvertTo-Json -InputObject $Body -Compress
        }
        $response = Invoke-WebRequest @request -Verbose:$false -Debug:$false
        $step.Actual = [int]$response.StatusCode
    }
    catch {
        # The client can throw on a blocked redirect. Retain its numeric status when available.
        $httpResponse = $_.Exception.Response
        if ($httpResponse -is [Net.Http.HttpResponseMessage] -or $httpResponse -is [Net.HttpWebResponse]) {
            $step.Actual = [int]$httpResponse.StatusCode
            throw "HTTP client rejected the response for $Name."
        }
        throw "No HTTP response recorded for $Name."
    }
    if ($step.Actual -ne $step.Expected) { throw "Unexpected HTTP status for $Name." }
    $step.Status = 'PASS'
    return $response
}

function Login([string]$Step, [string]$Username, [string]$Password) {
    $response = Invoke-Probe $Step POST '/api/v1/auth/login' '' @{ username = $Username; password = $Password }
    $session = $response.Content | ConvertFrom-Json
    if (-not $session.accessToken -or -not $session.refreshToken) { throw 'Session body incomplete.' }
    return $session
}

function Assert-Qa($User, [long]$Id, [bool]$Active) {
    if ($Id -le 20 -or $User.id -ne $Id -or $User.username -cne $qaName -or
        $User.isActive -ne $Active -or @($User.roleCodes).Count -ne 1 -or $User.roleCodes[0] -cne 'Warehouse') {
        throw 'Target is not the Warehouse QA account created by this run.'
    }
}

function Disable-Qa([string]$Step, [long]$Id, [string]$Token) {
    Assert-BoundApi
    $response = Invoke-Probe $Step PATCH "/api/v1/users/$Id" $Token @{ isActive = $false; reason = 'T08 session revocation QA' }
    Assert-Qa ($response.Content | ConvertFrom-Json) $Id $false
}

$admin = $null
$qaSession = $null
$creationAttempted = $false
$stage = 'ApiFixtureBinding'
$failed = $false
try {
    $checks.ApiFixtureBinding = 'FAIL'
    $boundApi = Get-BoundApiIdentity
    $checks.ApiFixtureBinding = 'PASS'
    $stage = 'SqlBefore'
    $checks.SqlBefore = 'FAIL'
    $sqlcmd = (Get-Command sqlcmd -CommandType Application | Select-Object -First 1).Source
    if ($null -ne (Get-QaFromSql)) { throw 'QA username already exists.' }
    $evidence.BusinessBefore = Get-BusinessSnapshot
    $checks.SqlBefore = 'PASS'
    $stage = 'HealthLive'
    $null = Invoke-Probe $stage GET '/health/live'
    $stage = 'HealthReady'
    $null = Invoke-Probe $stage GET '/health/ready'

    $stage = 'AdminLogin'
    if (-not $AdminPassword) { $AdminPassword = Read-Host 'Mật khẩu Admin của fixture Auth QA' -AsSecureString }
    Assert-BoundApi
    $admin = Login $stage $adminName ([Net.NetworkCredential]::new('', $AdminPassword).Password)
    if ($admin.mustChangePassword -ne $false) { throw 'Fixture Admin must already be active.' }
    $stage = 'AdminProfile'
    $profile = (Invoke-Probe $stage GET '/api/v1/auth/me' $admin.accessToken).Content | ConvertFrom-Json
    if ($profile.username -ine $adminName -or 'Admin' -notin $profile.roleCodes) { throw 'Fixture Admin identity mismatch.' }

    $initial = 'T08!aA7-' + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $updated = 'T08!aA7-' + [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(24))
    $stage = 'CreateQa'
    Assert-BoundApi
    $creationAttempted = $true
    $created = (Invoke-Probe $stage POST '/api/v1/users' $admin.accessToken @{
        username = $qaName; displayName = 'T08 session revocation QA'; roleCode = 'Warehouse'
        initialPassword = $initial; reason = 'T08 session revocation QA'
    }).Content | ConvertFrom-Json
    $stage = 'QaIdentity'
    $checks.QaIdentity = 'FAIL'
    $identity = Get-QaFromSql
    if (-not $identity -or -not $identity.Active) { throw 'New active QA account missing in fixture.' }
    Assert-Qa $created $identity.Id $true
    $evidence.QaId = $identity.Id
    $checks.QaIdentity = 'PASS'

    $stage = 'QaTemporaryLogin'
    Assert-BoundApi
    $temporary = Login $stage $qaName $initial
    if ($temporary.mustChangePassword -ne $true) { throw 'Initial password change was not required.' }
    $stage = 'QaChangePassword'
    Assert-BoundApi
    $null = Invoke-Probe $stage POST '/api/v1/auth/change-password' $temporary.accessToken @{
        currentPassword = $initial; newPassword = $updated
    }
    $stage = 'QaLogin'
    Assert-BoundApi
    $qaSession = Login $stage $qaName $updated
    if ($qaSession.mustChangePassword -ne $false) { throw 'QA still requires password change.' }
    # JWT exp is serialized in whole seconds. Keep a conservative margin from the DTO timestamp.
    $accessExpiry = ([datetimeoffset]$qaSession.accessTokenExpiresAtUtc).AddSeconds(-1)
    $refreshExpiry = [datetimeoffset]$qaSession.refreshTokenExpiresAtUtc
    $purchase = '/api/v1/documents?docType=purchase'
    $stage = 'QaReadBefore'
    $null = Invoke-Probe $stage GET $purchase $qaSession.accessToken
    $stage = 'InspectQa'
    $target = (Invoke-Probe $stage GET "/api/v1/users/$($evidence.QaId)" $admin.accessToken).Content | ConvertFrom-Json
    Assert-Qa $target $evidence.QaId $true

    $stage = 'AccessStillValid'
    $checks.AccessStillValid = 'FAIL'
    $evidence.AccessUnexpiredAtDisable = [datetimeoffset]::UtcNow -lt $accessExpiry
    if (-not $evidence.AccessUnexpiredAtDisable) { throw 'QA access expired before disable.' }
    $stage = 'DisableQa'
    Disable-Qa $stage $evidence.QaId $admin.accessToken
    $stage = 'QaReadAfter'
    try { $null = Invoke-Probe $stage GET $purchase $qaSession.accessToken }
    catch { $failed = $true; $evidence.MainFailureStage = $stage }
    finally {
        $evidence.AccessUnexpiredAfterProbe = [datetimeoffset]::UtcNow -lt $accessExpiry
        $evidence.AccessRevoked = $steps.QaReadAfter.Actual -eq 401 -and $evidence.AccessUnexpiredAfterProbe
    }
    if ($evidence.AccessUnexpiredAfterProbe) { $checks.AccessStillValid = 'PASS' }
    if (-not $evidence.AccessRevoked) { $failed = $true; $evidence.MainFailureStage = $stage }
    $stage = 'QaRefreshAfter'
    $checks.RefreshStillValid = 'FAIL'
    try {
        Assert-BoundApi
        $null = Invoke-Probe $stage POST '/api/v1/auth/refresh' '' @{ refreshToken = $qaSession.refreshToken }
    }
    catch {
        $failed = $true
        if (-not $evidence.MainFailureStage) { $evidence.MainFailureStage = $stage }
    }
    finally {
        $evidence.RefreshUnexpiredAfterProbe = [datetimeoffset]::UtcNow -lt $refreshExpiry
        $evidence.RefreshRevoked = $steps.QaRefreshAfter.Actual -eq 401 -and $evidence.RefreshUnexpiredAfterProbe
    }
    if ($evidence.RefreshUnexpiredAfterProbe) { $checks.RefreshStillValid = 'PASS' }
    if (-not $evidence.RefreshRevoked) {
        $failed = $true
        if (-not $evidence.MainFailureStage) { $evidence.MainFailureStage = $stage }
    }
    $stage = 'AdminReadAfter'
    try { $null = Invoke-Probe $stage GET $purchase $admin.accessToken }
    catch {
        $failed = $true
        if (-not $evidence.MainFailureStage) { $evidence.MainFailureStage = $stage }
    }
    $stage = 'AdminProfileAfter'
    $null = Invoke-Probe $stage GET '/api/v1/auth/me' $admin.accessToken
    $evidence.AdminStillActive = $steps.AdminReadAfter.Actual -eq 200 -and $steps.AdminProfileAfter.Actual -eq 200
}
catch {
    $failed = $true
    if (-not $evidence.MainFailureStage) { $evidence.MainFailureStage = $stage }
    if ($stage -eq 'ApiFixtureBinding' -and -not $evidence.BindingFailure) {
        $evidence.BindingFailure = @{ Code = 'BindingCheckFailed'; Message = 'An unexpected binding check error occurred.' }
    }
}
finally {
    if ($creationAttempted) {
        $checks.Cleanup = 'FAIL'
        $cleanupStage = 'FindQaInSql'
        try {
            $identity = Get-QaFromSql
            if (-not $identity -and $null -eq $steps.CreateQa.Actual) {
                # Reconcile a timed-out create without retrying the mutation.
                for ($attempt = 0; $attempt -lt 3 -and -not $identity; $attempt++) {
                    Start-Sleep -Seconds 1
                    $identity = Get-QaFromSql
                }
                if (-not $identity) { throw 'No response to create and QA account could not be reconciled.' }
            }
            if ($identity) {
                if ($evidence.QaId -and $evidence.QaId -ne $identity.Id) { throw 'QA ID mismatch during cleanup.' }
                $evidence.QaId = $identity.Id
                if ($identity.Active) {
                    $cleanupStage = 'CleanupApiBinding'
                    Assert-BoundApi
                    if (-not $admin -or [datetimeoffset]::UtcNow -ge [datetimeoffset]$admin.accessTokenExpiresAtUtc) {
                        $cleanupStage = 'RecoveryAdminLogin'
                        $admin = Login $cleanupStage $adminName ([Net.NetworkCredential]::new('', $AdminPassword).Password)
                    }
                    $cleanupStage = 'CleanupInspectQa'
                    $target = (Invoke-Probe $cleanupStage GET "/api/v1/users/$($identity.Id)" $admin.accessToken).Content | ConvertFrom-Json
                    Assert-Qa $target $identity.Id $true
                    $cleanupStage = 'CleanupDisableQa'
                    try { Disable-Qa $cleanupStage $identity.Id $admin.accessToken }
                    catch {
                        # A lost PATCH response can still have committed. Confirm through SQL below.
                        $failed = $true
                        $evidence.CleanupFailureStage = $cleanupStage
                    }
                    $cleanupStage = 'ConfirmInactiveInSql'
                    $identity = Get-QaFromSql
                    if (-not $identity -or $identity.Id -ne $evidence.QaId -or $identity.Active) {
                        throw 'Cannot verify cleanup of QA account.'
                    }
                }
            }
            elseif ($steps.CreateQa.Actual -eq 201 -or $evidence.QaId) { throw 'Created QA row missing from fixture.' }
            $checks.Cleanup = 'PASS'
        }
        catch {
            $failed = $true
            $evidence.CleanupFailureStage = $cleanupStage
        }
    }
    if ($evidence.BusinessBefore) {
        $checks.SqlAfter = 'FAIL'
        try {
            $evidence.BusinessAfter = Get-BusinessSnapshot
            $checks.SqlAfter = 'PASS'
            $checks.BusinessUnchanged = 'FAIL'
            if ((ConvertTo-Json $evidence.BusinessBefore -Compress) -cne (ConvertTo-Json $evidence.BusinessAfter -Compress)) {
                throw 'Business snapshot changed.'
            }
            $checks.BusinessUnchanged = 'PASS'
        }
        catch { $failed = $true }
    }
    $initial = $updated = $temporary = $qaSession = $admin = $AdminPassword = $null
    $evidence.CompletedAtUtc = [datetimeoffset]::UtcNow.ToString('o')
    $evidence.Passed = -not $failed -and $evidence.AccessRevoked -and $evidence.RefreshRevoked -and
        $evidence.AdminStillActive -and $checks.BusinessUnchanged -eq 'PASS' -and $checks.Cleanup -eq 'PASS'

    $folder = Join-Path $root 'artifacts/test-results'
    $null = [IO.Directory]::CreateDirectory($folder)
    $prefix = Join-Path $folder "t08-revocation-$run"
    $markdown = @(
        '# T08 · Kiểm chứng HTTP thu hồi phiên', '',
        "- Lần chạy $run", "- Fixture $Database", "- API $base",
        "- QA $qaName (ID $($evidence.QaId))",
        "- Access còn hạn trước PATCH và sau GET $($evidence.AccessUnexpiredAtDisable) / $($evidence.AccessUnexpiredAfterProbe)",
        "- Refresh còn hạn sau probe $($evidence.RefreshUnexpiredAfterProbe)",
        "- Access bị thu hồi / refresh bị thu hồi / Admin còn hoạt động $($evidence.AccessRevoked) / $($evidence.RefreshRevoked) / $($evidence.AdminStillActive)",
        "- Bước lỗi chính $($evidence.MainFailureStage). Bước lỗi cleanup $($evidence.CleanupFailureStage).",
        "- Guard API $($evidence.BindingFailure.Code) $($evidence.BindingFailure.Message)",
        '', '| Yêu cầu | UTC | HTTP mong đợi | HTTP thực tế | Kết quả |', '|---|---|---:|---:|---|'
    )
    foreach ($key in $steps.Keys) {
        $step = $steps[$key]
        $markdown += "| $key | $($step.RequestedAtUtc) | $($step.Expected) | $($step.Actual) | $($step.Status) |"
    }
    $markdown += ''
    foreach ($key in $checks.Keys) { $markdown += "- $key $($checks[$key])" }
    if ($evidence.BusinessBefore -and $evidence.BusinessAfter) {
        $markdown += '', '| Bảng | Số dòng trước | Số dòng sau | SHA-256 khớp |', '|---|---:|---:|---|'
        foreach ($name in $evidence.BusinessBefore.Keys) {
            $before = $evidence.BusinessBefore[$name]
            $after = $evidence.BusinessAfter[$name]
            $markdown += "| $name | $($before.Rows) | $($after.Rows) | $($before.Sha256 -ceq $after.Sha256) |"
        }
    }
    $markdown += '', 'JSON đi kèm chứa số dòng và SHA-256 từng bảng trước/sau.', '',
        "Kết quả chung $(if ($evidence.Passed) { 'PASS' } else { 'FAIL' })."
    foreach ($file in @(
        @{ Path = "$prefix.json"; Content = ($evidence | ConvertTo-Json -Depth 8) }
        @{ Path = "$prefix.md"; Content = ($markdown -join "`n") }
    )) {
        $stream = [IO.File]::Open($file.Path, [IO.FileMode]::CreateNew)
        $writer = [IO.StreamWriter]::new($stream)
        try { $writer.WriteLine($file.Content) } finally { $writer.Dispose() }
    }
    Write-Host "Evidence: $prefix.json and $prefix.md"
}

if (-not $evidence.Passed) { throw 'T08 revocation verification failed. See the sanitized evidence files.' }
