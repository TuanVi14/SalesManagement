function Assert-T10QaListener([int]$Port,[int]$ProcessId) {
    $listeners = @(Get-NetTCPConnection -LocalPort $Port -State Listen -ErrorAction SilentlyContinue)
    if ($listeners.Count -ne 1 -or $listeners[0].LocalAddress -cne '127.0.0.1' -or
        $listeners[0].OwningProcess -ne $ProcessId) { throw 'Unexpected QA loopback listener identity.' }
}

function Invoke-T10QaRelay($Context,$Seed,[long]$ReturnId,[ValidateSet('get','post')][string]$Mode,[scriptblock]$Action) {
    $launch = Get-Content -LiteralPath $Context.LaunchPath -Raw | ConvertFrom-Json
    if ($launch.database -cne $Context.Database -or $launch.apiUrl -cne $Context.ApiUrl) {
        throw 'Unexpected QA launch for the relay.'
    }
    Assert-T10QaListener ([uri]$launch.apiUrl).Port $launch.apiPid
    $project = Join-Path $Context.Root 'scripts/t10-qa-relay/T10QaRelay.csproj'
    $output = Join-Path $Context.EvidenceFolder 'relay-bin'
    & dotnet build $project -c Release -o $output | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw 'QA relay build failed.' }
    $exe = Join-Path $output 'T10QaRelay.exe'
    $sourceFiles = @($project,(Join-Path (Split-Path $project) 'Program.cs'),$exe,(Join-Path $output 'T10QaRelay.dll'))
    $sourceFiles | Get-FileHash | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Context.EvidenceFolder 'relay-hashes.json')
    $listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
    try {
        $listener.Start()
        $port = $listener.LocalEndpoint.Port
    } finally { $listener.Stop() }
    $log = Join-Path $Context.EvidenceFolder 'relay.jsonl'
    $arm = Join-Path $Context.EvidenceFolder 'arm-get-timeout'
    $args = @('--launch-manifest', $Context.LaunchPath, '--draft-id', $ReturnId, '--draft-note', $Seed.CaseCode,
        '--original-id', $Seed.OriginId, '--listen-port', $port, '--evidence', $log, '--mode', $Mode)
    if ($Mode -eq 'get') { $args += @('--arm-file',$arm) }
    $start = [Diagnostics.ProcessStartInfo]::new($exe)
    $start.WorkingDirectory = $output
    $start.UseShellExecute = $false
    $start.CreateNoWindow = $true
    foreach ($argument in $args) { $start.ArgumentList.Add([string]$argument) }
    $relay = [Diagnostics.Process]::Start($start)
    try {
        if ($relay.Path -ine $exe) { throw 'Unexpected relay executable.' }
        @{ pid=$relay.Id; executable=$relay.Path; upstreamPid=$launch.apiPid; port=$port; mode=$Mode
            startedAt=$relay.StartTime.ToUniversalTime(); sourceId=$Seed.OriginId; documentId=$ReturnId } |
            ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Context.EvidenceFolder 'relay-process.json')
        $null = Wait-T10Ui { Test-Path -LiteralPath $log -PathType Leaf } 'QA relay evidence file'
        $null = Wait-T10RelayEvent $log 'relay-ready'
        Assert-T10QaListener $port $relay.Id
        $relayContext = $Context.Clone()
        $relayContext.ApiUrl = "https://localhost:$port"
        & $Action $relayContext $log $arm
    } finally {
        if (-not $relay.HasExited) {
            $relay.Kill()
            if (-not $relay.WaitForExit(5000)) { throw 'QA relay failed to exit.' }
        }
        $relay.Dispose()
        Assert-T10QaListener ([uri]$launch.apiUrl).Port $launch.apiPid
    }
}

function Wait-T10RelayEvent([string]$Log,[string]$Event) {
    Wait-T10Ui {
        $entry = Get-Content -LiteralPath $Log | ForEach-Object { ConvertFrom-Json $_ -ErrorAction SilentlyContinue } |
            Where-Object eventName -ceq $Event
        if (@($entry).Count -gt 1) { throw "Unexpected duplicate QA relay event $Event." }
        $entry
    } "QA relay event $Event"
}

function Assert-T10RecoveryReadOnly($Editor,[string]$CaseCode,[string]$Number) {
    $null = Wait-T10Ui { Find-T10Ui $Editor -Name "$Number · Đã ghi sổ" -Type ([Windows.Automation.ControlType]::Text) } 'exact Posted heading'
    $note = Get-T10Ui $Editor 'ReturnNote'
    if ($note.Current.IsEnabled -or $note.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -cne $CaseCode -or
        (Get-T10Ui $Editor 'ReturnSave').Current.IsEnabled -or (Get-T10Ui $Editor 'ReturnPost').Current.IsEnabled -or
        (Find-T10Ui $Editor 'ReturnRetry' -Enabled)) { throw 'Recovered return is not the expected read-only document.' }
}

function Invoke-T10RecoveryFault($Context) {
    $seed = New-T10E2eScenarioSeed $Context.Session 'SaleDebt' $Context.CaseCode
    $null = Save-T10AdvancedSnapshot $Context $seed 'before'
    $scope = Open-T10AdvancedReturnPage $Context.ProcessId 'sale'
    $draft = New-T10StaleCaseDraft $scope $seed $Context.CaseCode
    $id = $draft.Id
    $saved = Save-T10AdvancedSnapshot $Context $seed 'draft' -DraftId $id
    & $Context.Capture 'draft' 'sale'
    $mode = if ($Context.Case -eq 'GetTimeoutRecovery') { 'get' } else { 'post' }
    $number = "Nháp #$id"
    if ($mode -eq 'get') {
        Open-T10Ui $draft.Editor 'ReturnPost'
        Invoke-T10AdvancedConfirmation $scope $draft.Editor $id 120000 120000 0
        $null = Wait-T10AdvancedNotice $draft.Editor 'Đã ghi sổ phiếu *'
        $posted = Save-T10AdvancedSnapshot $Context $seed 'posted' -DraftId $id
        if ($posted.docStatus -cne '1' -or $posted.docPostKeys -cne '1') { throw 'GET timeout prerequisite must be Posted once.' }
        $number = $posted.docNumber
    }
    Open-T10Ui $draft.Editor 'ReturnClose'
    $null = Wait-T10UiReturnList $scope.Page

    Invoke-T10QaRelay $Context $seed $id $mode {
        param($relayContext,$log,$arm)
        Invoke-T10SecondaryDesktop $relayContext 't04-fixture-admin' $Context.AdminPassword {
            param($secondaryPid)
            $proxyScope = Open-T10AdvancedReturnPage $secondaryPid 'sale'
            $filter = if ($mode -eq 'get') { $number } else { $Context.CaseCode }
            $editor = Open-T10AdvancedExistingReturn $proxyScope $number $Context.CaseCode -Filter $filter
            if ($mode -eq 'get') {
                $null = New-Item -ItemType File -Path $arm
                Open-T10Ui $editor 'ReturnReload'
                $null = Wait-T10RelayEvent $log 'target-get-delayed'
                $null = Wait-T10RelayEvent $log 'target-get-cancelled'
                $null = Wait-T10AdvancedNotice $editor '*quá chậm*'
                Save-T10VerifiedWindow $editor $secondaryPid $Context.DesktopExe $Context.EvidenceFolder 'get-timeout'
                $timedOut = Save-T10AdvancedSnapshot $Context $seed 'after-timeout' -DraftId $id
                Assert-T10AdvancedSnapshotEqual $posted $timedOut
            } else {
                Open-T10Ui $editor 'ReturnPost'
                Invoke-T10AdvancedConfirmation $proxyScope $editor $id 120000 120000 0
                $dropped = Wait-T10RelayEvent $log 'upstream-posted-response-dropped'
                if ($dropped.status -ne 200) { throw 'Relay did not observe the successful commit response.' }
                $null = Wait-T10AdvancedNotice $editor "Chưa xác định kết quả ghi sổ phiếu #$id.*"
                Save-T10VerifiedWindow $editor $secondaryPid $Context.DesktopExe $Context.EvidenceFolder 'post-unconfirmed'
                $posted = Save-T10AdvancedSnapshot $Context $seed 'committed' -DraftId $id
                if ($posted.docStatus -cne '1' -or $posted.docPostKeys -cne '1' -or
                    [int]$posted.docAuditCount -ne ([int]$saved.docAuditCount + 1) -or
                    [int]$posted.returnPostKeys -ne ([int]$saved.returnPostKeys + 1) -or
                    [decimal]$posted.stockQty -ne ([decimal]$saved.stockQty + 2) -or
                    [decimal]$posted.debt -ne ([decimal]$saved.debt - 120000) -or $posted.cash -cne $saved.cash) {
                    throw 'Unexpected SQL results after the single committed Desktop post.'
                }
            }
            Open-T10Ui $editor 'ReturnReload'
            $lookup = Wait-T10RelayEvent $log 'desktop-lookup-returned-posted'
            if ($lookup.status -ne 200) { throw 'Desktop did not receive the verified Posted lookup.' }
            Assert-T10RecoveryReadOnly $editor $Context.CaseCode $posted.docNumber
            Save-T10VerifiedWindow $editor $secondaryPid $Context.DesktopExe $Context.EvidenceFolder 'recovered'
            if ($mode -eq 'post') {
                $replay = Wait-T10RelayEvent $log 'qa-identical-api-replay'
                if ($replay.status -ne 200 -or -not $replay.matchesOriginal -or
                    -not $replay.keyFingerprint -or $replay.keyFingerprint -cne $dropped.keyFingerprint) {
                    throw 'Verified relay replay did not return the same result.'
                }
            }
            $recovered = Save-T10AdvancedSnapshot $Context $seed 'recovered' -DraftId $id
            Assert-T10AdvancedSnapshotEqual $posted $recovered
            Open-T10Ui $editor 'ReturnClose'
            $editor = Open-T10AdvancedExistingReturn $proxyScope $posted.docNumber $Context.CaseCode -Filter $posted.docNumber
            Assert-T10RecoveryReadOnly $editor $Context.CaseCode $posted.docNumber
            Save-T10VerifiedWindow $editor $secondaryPid $Context.DesktopExe $Context.EvidenceFolder 'lookup'
            $final = Save-T10AdvancedSnapshot $Context $seed 'lookup' -DraftId $id
            Assert-T10AdvancedSnapshotEqual $posted $final
            Open-T10Ui $editor 'ReturnClose'
        }
    }
    if ($mode -eq 'get') {
        return "The isolated relay timed out GET for Posted return #$id once. Desktop recovered that ID with unchanged SQL snapshots."
    }
    "Relay dropped the successful post response for #$id. Desktop looked up the same Posted return. One identical replay preserved all SQL metrics."
}
