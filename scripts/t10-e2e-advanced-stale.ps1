function New-T10StaleCaseDraft($Scope,$Seed,[string]$Note) {
    $editor = New-T10AdvancedReturnEditor $Scope $Seed.OriginNumber $Note
    Set-T10AdvancedQuantity $editor $Scope.ProcessId 2
    Open-T10Ui $editor 'ReturnPreview'
    Test-T10UiAmount $editor 'ReturnTotal' $Seed.ExpectedTotal
    Test-T10UiAmount $editor 'ReturnDebtReduction' $Seed.ExpectedDebtReduction
    Test-T10UiAmount $editor 'ReturnRefund' $Seed.ExpectedRefund
    Open-T10Ui $editor 'ReturnSave'
    $notice = Wait-T10AdvancedNotice $editor 'Đã lưu nháp #*'
    if ($notice -notmatch '#([0-9]+)') { throw 'Cannot verify saved QA draft ID.' }
    @{ Editor=$editor; Id=[long]$Matches[1] }
}

function New-T10StaleReload($Scope,$Editor) {
    $owner = [IntPtr]$Editor.Current.NativeWindowHandle
    $reload = Get-T10Ui $Editor 'ReturnReload' -Enabled -Type ([Windows.Automation.ControlType]::Button)
    if (-not [T10E2e.Native]::QueueButtonClick([IntPtr]$reload.Current.NativeWindowHandle,$owner,$Scope.ProcessId)) {
        throw 'Cannot open the verified stale reload confirmation.'
    }
    $confirm = Wait-T10Ui {
        foreach ($handle in [T10E2e.Native]::Windows($Scope.ProcessId)) {
            if ($handle -eq $owner -or -not (Test-T10UiOwner $handle $owner)) { continue }
            $window = [Windows.Automation.AutomationElement]::FromHandle($handle)
            if ($window.Current.ClassName -cne '#32770' -or $window.Current.ProcessId -ne $Scope.ProcessId) { continue }
            $message = Find-T10Ui $window -Name 'Tra cứu sẽ bỏ các thay đổi chưa lưu. Tiếp tục?'
            $yes = Find-T10Ui $window '6' -Enabled
            if ($message -and $yes -and $yes.Current.ClassName -ceq 'Button') {
                return @{ Window=$handle; Button=[IntPtr]$yes.Current.NativeWindowHandle }
            }
        }
    } 'owned stale reload confirmation'
    if ([T10E2e.Native]::GetDlgCtrlID($confirm.Button) -ne 6 -or
        -not [T10E2e.Native]::QueueButtonClick($confirm.Button,$confirm.Window,$Scope.ProcessId)) {
        throw 'Cannot confirm discard and reload in the verified QA dialog.'
    }
}

function Invoke-T10AdvancedStale($Context) {
    $caseCode = $Context.CaseCode
    $session = $Context.Session
    $scenario = if ($Context.Case -eq 'StaleVersion') { 'SaleDebt' } else { 'SaleRefund' }
    $seed = New-T10E2eScenarioSeed $session $scenario $caseCode
    $null = Save-T10AdvancedSnapshot $Context $seed 'before'
    $scope = Open-T10AdvancedReturnPage $Context.ProcessId 'sale'
    $draft = New-T10StaleCaseDraft $scope $seed $caseCode
    $id = $draft.Id
    $editor = $draft.Editor
    $saved = Save-T10AdvancedSnapshot $Context $seed 'draft' -DraftId $id
    & $Context.Capture 'draft' 'sale'
    if ($Context.Case -eq 'StaleVersion') {
        $secondNote = "$caseCode-B"
        Set-T10UiValue (Get-T10Ui $editor 'ReturnNote' -Enabled) "$caseCode-A"
        Invoke-T10SecondaryDesktop $Context 't04-fixture-admin' $Context.AdminPassword {
            param($secondaryPid)
            $secondaryScope = Open-T10AdvancedReturnPage $secondaryPid 'sale'
            $secondaryEditor = Open-T10AdvancedExistingReturn $secondaryScope "Nháp #$id" $caseCode
            Set-T10UiValue (Get-T10Ui $secondaryEditor 'ReturnNote' -Enabled) $secondNote
            Open-T10Ui $secondaryEditor 'ReturnSave'
            $null = Wait-T10AdvancedNotice $secondaryEditor "Đã lưu nháp #$id."
            Open-T10Ui $secondaryEditor 'ReturnClose'
            $null = Wait-T10UiReturnList $secondaryScope.Page
        }
        $winner = Invoke-T10E2eApi $session GET "api/v1/documents/returns/sale/$id"
        $beforeStale = Save-T10AdvancedSnapshot $Context $seed 'winner' -DraftId $id
        if ($winner.note -cne $secondNote -or $beforeStale.docVersion -ceq $saved.docVersion -or $beforeStale.docStatus -cne '0') {
            throw 'Desktop B did not save a different version of the same draft.'
        }
        Open-T10Ui $editor 'ReturnSave'
        $null = Wait-T10AdvancedNotice $editor 'Chứng từ đã thay đổi. Tra cứu lại trước khi thao tác.'
        $afterStale = Save-T10AdvancedSnapshot $Context $seed 'stale-rejected' -DraftId $id
        Assert-T10AdvancedSnapshotEqual $beforeStale $afterStale
        & $Context.Capture 'stale-rejected' 'sale'
        New-T10StaleReload $scope $editor
        $null = Wait-T10Ui {
            $note = Find-T10Ui $editor 'ReturnNote' -Enabled
            $note -and $note.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -ceq $secondNote
        } 'winner note reloaded in Desktop A'
        $reloaded = Save-T10AdvancedSnapshot $Context $seed 'reloaded' -DraftId $id
        Assert-T10AdvancedSnapshotEqual $beforeStale $reloaded
        & $Context.Capture 'lookup' 'sale'
        Open-T10Ui $editor 'ReturnClose'
        $null = Wait-T10UiReturnList $scope.Page
        return "Desktop B saved draft #$id first. Desktop A rejected its stale save, then reloaded B's note. SQL state was unchanged by rejection and reload."
    }

    $route = 'api/v1/documents/returns/sale'
    $origin = Invoke-T10E2eApi $session GET "$route/originals/$($seed.OriginId)"
    $sibling = Invoke-T10E2eApi $session POST $route -ExpectedStatus 201 -Body @{
        originalDocumentId=$seed.OriginId; businessDate=$seed.BusinessDate; note="$caseCode-SIBLING"
        lines=@(@{originalLineId=$origin.lines[0].id;quantity=1})
    }
    $posted = Invoke-T10E2eApi $session POST "$route/$($sibling.id)/post" -Idempotent -Body @{expectedVersion=$sibling.rowVersion}
    if ($posted.status -ne 1 -or $posted.total -ne 60000 -or $posted.debtReduction -ne 60000 -or $posted.refundAmount) {
        throw 'The sibling return did not consume the expected original debt.'
    }
    $beforeReview = Save-T10AdvancedSnapshot $Context $seed 'changed-source' -DraftId $id
    if ($beforeReview.docVersion -cne $saved.docVersion -or $beforeReview.debt -ne '0') {
        throw 'Competing return changed the target draft or did not reduce source debt to zero.'
    }
    Open-T10Ui $editor 'ReturnPost'
    $null = Wait-T10AdvancedNotice $editor 'Lượng còn trả hoặc tiền đối trừ, hoàn đã thay đổi. Kiểm tra lại trước khi xác nhận ghi sổ.'
    Test-T10UiAmount $editor 'ReturnTotal' 120000
    Test-T10UiAmount $editor 'ReturnDebtReduction' 0
    Test-T10UiAmount $editor 'ReturnRefund' 120000
    $reviewed = Save-T10AdvancedSnapshot $Context $seed 'preview-requoted' -DraftId $id
    Assert-T10AdvancedSnapshotEqual $beforeReview $reviewed
    & $Context.Capture 'preview-requoted' 'sale'
    Select-T10UiCombo $editor 'ReturnCash' $seed.CashAccountName
    Open-T10Ui $editor 'ReturnPost'
    Invoke-T10AdvancedConfirmation $scope $editor $id 120000 0 120000 -Cancel
    $null = Wait-T10AdvancedNotice $editor 'Chưa ghi sổ. Phiếu vẫn là nháp.'
    $cancelled = Save-T10AdvancedSnapshot $Context $seed 'new-confirmation-cancelled' -DraftId $id
    Assert-T10AdvancedSnapshotEqual $beforeReview $cancelled
    & $Context.Capture 'cancelled' 'sale'
    Open-T10Ui $editor 'ReturnClose'
    $null = Wait-T10UiReturnList $scope.Page
    "Desktop required a new confirmation for draft #$id, with debt reduction 0 and refund 120000. Cancel left all SQL metrics unchanged."
}
