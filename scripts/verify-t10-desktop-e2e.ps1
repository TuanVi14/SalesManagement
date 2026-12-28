#Requires -Version 7.4
[CmdletBinding(DefaultParameterSetName='Plan')]
param(
    [Parameter(ParameterSetName='Plan')][switch]$Plan,
    [Parameter(Mandatory,ParameterSetName='Run')][switch]$Run,
    [ValidateSet('Standard','Advanced','Security','Recovery','All')][string]$Group = 'Standard',
    [string[]]$Scenario,
    [ValidatePattern('\ASalesManagement_T04_T10_[0-9]{17}\z')][string]$Database,
    [Parameter(ParameterSetName='Run')][SecureString]$AdminPassword,
    [Parameter(ParameterSetName='Run')][switch]$KeepDesktopOpen
)

$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 't10-e2e-report.ps1')
$catalog = Get-T10E2eCases
$Scenario = @($Scenario | ForEach-Object {
    switch ($_) {
        'InsufficientStockAndCash' { 'InsufficientStock'; 'InsufficientCash' }
        'StaleVersionAndPreviewChange' { 'StaleVersion'; 'PreviewChange' }
        'ResizeKeyboardConfirmationTooltip' { 'ResizeKeyboardConfirmation'; 'Tooltip' }
        default { if ($_) { $_ } }
    }
})
foreach ($id in $Scenario) {
    if (-not $catalog.Contains($id)) { throw "Unknown T10 scenario '$id'." }
    if ($PSBoundParameters.ContainsKey('Group') -and $Group -ne 'All' -and $catalog[$id].Group -ne $Group) {
        throw "Scenario '$id' does not belong to group '$Group'."
    }
}
$scenarios = if ($Scenario) { @($Scenario | Select-Object -Unique) } else {
    @($catalog.Keys | Where-Object { $Group -eq 'All' -or $catalog[$_].Group -eq $Group })
}
$extended = @($scenarios | Where-Object { $catalog[$_].Group -ne 'Standard' })
if ($Database -and $extended.Count) { throw 'Extended scenarios require a fresh QA fixture. Omit -Database.' }
$runnable = @($scenarios | Where-Object { $catalog[$_].Group -eq 'Standard' -or $catalog[$_].Handler })
if (-not $Run) {
    Write-Output 'PLAN. No build, fixture, process or artifacts will be created.'
    Write-Output "Desktop scenarios: $($scenarios -join ', ')"
    Write-Output "Implemented scenarios selected: $($runnable -join ', ')"
    Write-Output "Fixture: $(if ($Database) { $Database } else { 'new timestamped T10 QA fixture' })"
    Write-Output 'Validate Windows, .NET 10, SQL TCP/TLS and localhost certificate. Build and publish. Bootstrap guarded QA. Launch via HTTPS. Seed through real API. Use UI Automation for returns and read-only SQL for reconciliation. Keep evidence and clean up owned processes.'
    return
}

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$e2eRunStamp = [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
$reuse = [bool]$Database
if (-not $reuse) { $Database = "SalesManagement_T04_T10_$e2eRunStamp" }
$qaFolder = Join-Path $root "artifacts/t10-desktop-qa/$Database"
$resultFolder = Join-Path $root "artifacts/t10-desktop-e2e/$e2eRunStamp"
$null = New-Item -ItemType Directory -Path $resultFolder
$selectedGroups = @($scenarios | ForEach-Object { $catalog[$_].Group } | Select-Object -Unique)
$manifest = [ordered]@{ run = $e2eRunStamp; database = $Database; groups = $selectedGroups; scenarios = @($scenarios); existingFixture = $reuse }
$manifest | ConvertTo-Json | Set-Content (Join-Path $resultFolder 'manifest.json')
$e2eResults = [Collections.Generic.List[object]]::new()
$httpLog = Join-Path $resultFolder 'http.jsonl'
$uiLog = Join-Path $resultFolder 'uia.log'
$sqlServer = 'tcp:TUAN-VI\MSI'
$phase = 'preflight'
$ready = $false
$runFailed = $false

try {
    if (-not $runnable.Count) { exit 2 }
    if (-not $IsWindows -or -not [Environment]::UserInteractive -or [Diagnostics.Process]::GetCurrentProcess().SessionId -eq 0) {
        throw 'An interactive Windows desktop session is required.'
    }
    $sdk = & dotnet --version
    if ($LASTEXITCODE -ne 0 -or $sdk -notmatch '^10\.') { throw 'The .NET 10 SDK is required.' }
    $null = Get-Command sqlcmd -CommandType Application
    $now = Get-Date
    $cert = Get-ChildItem Cert:\CurrentUser\My | Where-Object {
        $_.Subject -eq 'CN=localhost' -and $_.HasPrivateKey -and $_.NotBefore -le $now -and $_.NotAfter -gt $now -and
        ((Test-Path ('Cert:\CurrentUser\Root\' + $_.Thumbprint)) -or (Test-Path ('Cert:\LocalMachine\Root\' + $_.Thumbprint)))
    } | Select-Object -First 1
    if (-not $cert) { throw 'Missing trusted localhost certificate.' }
    & sqlcmd -S $sqlServer -d master -E -N -b -l 5 -t 15 -Q @'
SET NOCOUNT ON;
IF UPPER(CONVERT(nvarchar(128), SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI'
 OR NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE')
 THROW 51000, 'Unexpected QA SQL/TLS identity', 1;
SELECT 'Verified QA SQL TCP/TLS';
'@
    if ($LASTEXITCODE -ne 0) { throw 'SQL TCP/TLS guard failed.' }
    . (Join-Path $PSScriptRoot 't10-e2e-ui.ps1')
    . (Join-Path $PSScriptRoot 't10-e2e-seed.ps1')
    if ($extended.Count) {
        . (Join-Path $PSScriptRoot 't10-e2e-advanced-ui.ps1')
        . (Join-Path $PSScriptRoot 't10-e2e-advanced-sql.ps1')
        . (Join-Path $PSScriptRoot 't10-e2e-capture.ps1')
        . (Join-Path $PSScriptRoot 't10-e2e-session.ps1')
        foreach ($helper in 't10-e2e-advanced-units.ps1','t10-e2e-advanced-balances.ps1','t10-e2e-advanced-stale.ps1',
            't10-e2e-security-auth.ps1','t10-e2e-security-roles.ps1','t10-e2e-security-access.ps1',
            't10-e2e-recovery.ps1','t10-e2e-recovery-keyboard.ps1','t10-e2e-recovery-tooltip.ps1') {
            $helperPath = Join-Path $PSScriptRoot $helper
            if (Test-Path -LiteralPath $helperPath -PathType Leaf) { . $helperPath }
        }
    }
    foreach ($caseId in $runnable) {
        $handler = $catalog[$caseId].Handler
        if ($handler -and -not (Get-Command $handler -CommandType Function -ErrorAction SilentlyContinue)) {
            throw "Missing QA handler for $caseId."
        }
    }
    $harnessFiles = @($PSCommandPath) + @(Get-ChildItem -LiteralPath $PSScriptRoot -File -Filter 't10-e2e-*.ps1' | ForEach-Object FullName)
    $harnessFiles | Get-FileHash | Select-Object Algorithm,Hash,Path | ConvertTo-Json |
        Set-Content -LiteralPath (Join-Path $resultFolder 'harness-hashes.json')
    $authName = "t10-desktop-auth-$Database.trx"
    $authPath = Join-Path $root "artifacts/test-results/$authName"
    if ($reuse -and -not (Test-Path -LiteralPath $authPath -PathType Leaf)) {
        throw 'Existing fixture must have its own successful Desktop bootstrap TRX.'
    }
    $phase = 'publish'
    & (Join-Path $PSScriptRoot 'publish-t10-desktop-qa.ps1')
    $hashes = Get-ChildItem (Join-Path $root 'artifacts/publish/t10') -Recurse -File |
        Where-Object Name -in 'SalesManagement.Api.exe','SalesManagement.Api.dll','SalesManagement.Desktop.exe','SalesManagement.Desktop.dll' |
        Get-FileHash
    if (@($hashes).Count -ne 4) { throw 'Publish hashes are incomplete.' }
    $hashes | ConvertTo-Json | Set-Content (Join-Path $resultFolder 'publish-hashes.json')
    if (-not $AdminPassword) { $AdminPassword = Read-Host 'QA-only Admin password' -AsSecureString }
    $phase = 'bootstrap'
    if (-not $reuse) { & (Join-Path $PSScriptRoot 'new-t09-desktop-fixture.ps1') -Database $Database -QaSuite T10 -AdminPassword $AdminPassword }
    Copy-Item -LiteralPath $authPath -Destination $resultFolder
    $phase = 'guarded launch and Desktop workflow'
    & (Join-Path $PSScriptRoot 'start-t09-desktop-local.ps1') -Database $Database -QaSuite T10 -KeepDesktopOpen:$KeepDesktopOpen -DesktopAction {
        param($launchPath)
        $launch = Get-Content -LiteralPath $launchPath -Raw | ConvertFrom-Json
        if ($launch.database -cne $Database -or $launch.apiUrl -cnotmatch '\Ahttps://localhost:[0-9]{1,5}\z') {
            throw 'Launch metadata does not match the intended QA fixture.'
        }
        foreach ($target in @(@($launch.apiPid,'api','Api'),@($launch.desktopPid,'desktop','Desktop'))) {
            $exe = (Resolve-Path (Join-Path $root "artifacts/publish/t10/$($target[1])/SalesManagement.$($target[2]).exe")).Path
            if ((Get-Process -Id $target[0]).Path -ine $exe) { throw 'Launch executable does not match the published binary.' }
            if ($target[1] -eq 'desktop') { $desktopExe = $exe }
        }
        Copy-Item -LiteralPath $launchPath -Destination $resultFolder
        $session = New-T10E2eApiSession -ApiUrl $launch.apiUrl -Password $AdminPassword
        try {
          'Signing in to the verified published Desktop.' | Add-Content $uiLog
          Connect-T10DesktopUi -ProcessId $launch.desktopPid -ApiUrl $launch.apiUrl -Username 't04-fixture-admin' -Password $AdminPassword `
              -ExecutablePath $desktopExe -EvidenceFolder $resultFolder
          foreach ($case in $runnable) {
            $definition = $catalog[$case]
            $caseCode = "QA10-$($definition.Tag)-$($e2eRunStamp.Substring(0,14))"
            $caseFolder = Join-Path $resultFolder $case
            $null = New-Item -ItemType Directory -Path $caseFolder
            $row = [ordered]@{ id=$case; method='Desktop UI Automation + read-only SQL'; expected=$definition.Expected; actual=''; status='FAIL'; artifact=$case; reason='' }
            $e2eResults.Add($row)
            $completed = [Collections.Generic.List[string]]::new()
            $firstHttp = $session.HttpResults.Count
            try {
                if ($definition.Handler) {
                    $row.method = 'API seed + published Desktop UI Automation + read-only SQL'
                    $captureExtended = {
                        param($stage,$kind)
                        $main = Get-T10UiWindow $launch.desktopPid 'ReturnsNavigation'
                        $caption = if ($kind -eq 'sale') { 'Trả hàng bán' } else { 'Trả hàng mua' }
                        $owner = [IntPtr]$main.Current.NativeWindowHandle
                        $editor = Get-T10UiWindow $launch.desktopPid 'ReturnSave' $caption -OwnerHandle $owner
                        Save-T10VerifiedWindow $editor $launch.desktopPid $desktopExe $caseFolder $stage
                    }
                    $context = @{ Case=$case; CaseCode=$caseCode; Session=$session; ProcessId=[int]$launch.desktopPid; Database=$Database
                        EvidenceFolder=$caseFolder; QaFolder=$qaFolder; Root=$root; Capture=$captureExtended; DesktopExe=$desktopExe
                        ApiUrl=$launch.apiUrl; LaunchPath=$launchPath; AdminPassword=$AdminPassword }
                    $script:t10UiEvidenceFolder = $caseFolder
                    Set-T10UiStep "Begin $case"
                    $row.actual = & $definition.Handler -Context $context
                    if ($row.actual -isnot [string] -or [string]::IsNullOrWhiteSpace($row.actual)) { throw 'Case did not report verified results.' }
                    $row.status = 'PASS'
                    "$case PASS: $($row.actual)" | Add-Content -LiteralPath $uiLog
                    continue
                }
                $row.method = 'API seed'
                $seed = New-T10E2eScenarioSeed -Session $session -Scenario $case -CaseCode $caseCode
                $seedKind = if ($case -like 'Sale*') { 'sale' } else { 'purchase' }
                $originPath = "api/v1/documents/returns/$seedKind/originals?search=$([uri]::EscapeDataString($caseCode))"
                $origins = Invoke-T10E2eApi -Session $session -Method GET -Path $originPath -ExpectedStatus 200
                if (@($origins.items | Where-Object { $_.id -eq $seed.OriginId }).Count -ne 1) {
                    throw 'Source is missing from the published return lookup.'
                }
                @{ scenario=$case; source='published HTTPS API'; originId=$seed.OriginId; originNumber=$seed.OriginNumber; status='PASS' } |
                    ConvertTo-Json -Compress | Add-Content $httpLog
                $row.method = 'Desktop UI Automation + read-only SQL'
                $snapshot = {
                    param($stage)
                    $file = Join-Path $qaFolder "t10-$case-$caseCode-$stage.json"
                    try {
                        & (Join-Path $PSScriptRoot 'verify-t10-desktop-transaction.ps1') -Database $Database -CaseCode $caseCode -Scenario $case -Stage $stage
                        $completed.Add($stage)
                        "$case SQL $stage PASS" | Add-Content $uiLog
                    } finally {
                        if (Test-Path -LiteralPath $file) { Copy-Item -LiteralPath $file -Destination $caseFolder }
                    }
                }
                $capture = {
                    param($stage)
                    $old = @(Get-ChildItem -LiteralPath $qaFolder -File -Filter 't10-real-*' | ForEach-Object Name)
                    $kind = if ($case -like 'Sale*') { 'sale' } else { 'purchase' }
                    try { & (Join-Path $PSScriptRoot 'save-t09-desktop-evidence.ps1') -Database $Database -QaSuite T10 -ReturnKind $kind -Stage $stage -DelaySeconds 2 }
                    finally {
                        Get-ChildItem -LiteralPath $qaFolder -File -Filter 't10-real-*' | Where-Object Name -notin $old |
                            Copy-Item -Destination $caseFolder
                    }
                }
                Invoke-T10DesktopReturnUi -ProcessId $launch.desktopPid -Scenario $case -OriginNumber $seed.OriginNumber -CaseCode $caseCode `
                    -Snapshot $snapshot -Capture $capture -EvidenceFolder $caseFolder
                if (($completed -join ',') -ne 'before,draft,posted,lookup') { throw 'Required snapshot sequence is incomplete.' }
                $row.actual = 'Preview, saved draft, posted read-only and lookup matched the UI and SQL assertions.'
                $row.status = 'PASS'
            } catch {
                if ($definition.Handler) { Save-T10UiFailure }
                $row.reason = if ($row.method -eq 'API seed') { "API seed stopped ($($_.Exception.GetType().Name))." }
                    else { $_.Exception.Message }
                $row.actual = if ($definition.Handler) {
                    $lastUiStep = $script:t10UiStep
                    "Last UI step: $lastUiStep"
                } else { "Last completed stage: $($completed -join ', ')" }
                "$case FAIL: $($row.reason)" | Add-Content $uiLog
                break
            } finally {
                if ($definition.Handler) {
                    $caseHttpLog = Join-Path $caseFolder 'http.jsonl'
                    $session.HttpResults | Select-Object -Skip $firstHttp |
                        ForEach-Object { $_ | ConvertTo-Json -Compress } | Set-Content -LiteralPath $caseHttpLog
                }
            }
          }
        } finally {
            foreach ($entry in $session.HttpResults) { $entry | ConvertTo-Json -Compress | Add-Content $httpLog }
            $session.Client.Dispose()
        }
    }
    $ready = $true
} catch {
    $runFailed = $true
    $reason = if ($phase -eq 'guarded launch and Desktop workflow') {
        $_.ScriptStackTrace | Add-Content $uiLog
        $_.Exception.Message | Add-Content $uiLog
        "Startup or UI login failed ($($_.Exception.GetType().Name)) at $(Split-Path $_.InvocationInfo.ScriptName -Leaf):$($_.InvocationInfo.ScriptLineNumber)."
    }
        else { $_.Exception.Message }
    $e2eResults.Add([ordered]@{id='setup'; method='QA infrastructure'; expected='Guarded Windows fixture and launch'; actual=$phase; status='FAIL'; artifact='manifest.json'; reason=$reason})
} finally {
    if ($AdminPassword -and -not $PSBoundParameters.ContainsKey('AdminPassword')) { $AdminPassword.Dispose() }
    foreach ($case in $catalog.Keys) {
        if ($case -notin @($e2eResults | ForEach-Object id)) {
            $e2eResults.Add([ordered]@{id=$case; method='Desktop UI Automation'; expected=$catalog[$case].Expected; actual='No verified UI run'; status='NOT RUN'; artifact='';
                reason=$(if ($case -notin $scenarios) { 'Not selected' } elseif ($case -notin $runnable) { 'Requires separate Desktop scenario' } else { 'Stopped before this case' })})
        }
    }
    Write-T10E2eReport $e2eResults $resultFolder $Database
    Write-Host "Evidence: $resultFolder"
}
if ($runFailed -or @($e2eResults | Where-Object status -eq 'FAIL').Count) { exit 1 }
if (-not $ready -or @($e2eResults | Where-Object status -eq 'NOT RUN').Count) { exit 2 }
