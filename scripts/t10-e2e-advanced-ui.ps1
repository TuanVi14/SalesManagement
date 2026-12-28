function Open-T10AdvancedReturnPage([int]$ProcessId,[ValidateSet('sale','purchase')][string]$Kind) {
    if ($script:t10UiPid -ne $ProcessId) { throw 'The verified UI context does not match the requested Desktop.' }
    $main = Get-T10UiWindow $ProcessId 'ReturnsNavigation'
    $tab = if ($Kind -eq 'sale') { 'SaleReturnTab' } else { 'PurchaseReturnTab' }
    $caption = if ($Kind -eq 'sale') { 'Trả hàng bán' } else { 'Trả hàng mua' }
    $tabType = [Windows.Automation.ControlType]::Tab
    $tabs = Find-T10Ui $main 'ReturnKinds' -Type $tabType
    if (-not $tabs) {
        Open-T10Ui $main 'ReturnsNavigation'
        $tabs = Get-T10Ui $main 'ReturnKinds' -Type $tabType
    }
    $item = Wait-T10Ui {
        $candidate = Find-T10Ui $tabs $tab -Type ([Windows.Automation.ControlType]::TabItem)
        if ($candidate) { return $candidate }
        Find-T10Ui $tabs -Name $caption -Type ([Windows.Automation.ControlType]::TabItem)
    } "tab item $tab"
    $selection = $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
    if (-not $selection.Current.IsSelected) { $selection.Select() }
    $page = Wait-T10Ui {
        if (-not $selection.Current.IsSelected) { return }
        $pane = Find-T10Ui $tabs $tab -Name $caption -Type ([Windows.Automation.ControlType]::Pane)
        if ($pane -and (Find-T10Ui $pane 'ReturnList' -Type ([Windows.Automation.ControlType]::DataGrid))) { $pane }
    } "selected $tab list"
    $null = Wait-T10UiReturnList $page
    @{ Page=$page; MainHandle=[IntPtr]$main.Current.NativeWindowHandle; Caption=$caption; ProcessId=$ProcessId; Kind=$Kind }
}

function Wait-T10AdvancedNotice($Editor,[string]$Pattern) {
    Wait-T10Ui {
        $notice = Find-T10Ui $Editor 'ReturnNotice' -Type ([Windows.Automation.ControlType]::Text)
        if ($notice -and $notice.Current.Name -like $Pattern) { $notice.Current.Name }
    } "editor notice matching $Pattern"
}

function New-T10AdvancedReturnEditor($Scope,[string]$OriginNumber,[string]$Note) {
    Open-T10Ui $Scope.Page 'ReturnAdd'
    $editor = Get-T10UiWindow $Scope.ProcessId 'ReturnSave' $Scope.Caption -OwnerHandle $Scope.MainHandle
    Set-T10UiValue (Get-T10Ui $editor 'ReturnOriginSearch' -Enabled) $OriginNumber
    Open-T10Ui $editor 'ReturnFindOrigin'
    $null = Wait-T10AdvancedNotice $editor 'Có 1 hóa đơn phù hợp.'
    Open-T10Ui $editor 'ReturnSelectOrigin'
    $null = Get-T10Ui $editor 'ReturnPreview' -Enabled
    Set-T10UiValue (Get-T10Ui $editor 'ReturnNote' -Enabled) $Note
    $editor
}

function Open-T10AdvancedExistingReturn($Scope,[string]$NumberOrDraftLabel,[string]$ExpectedNote,[string]$Filter = $ExpectedNote) {
    $null = Wait-T10UiReturnList $Scope.Page
    Set-T10UiValue (Get-T10Ui $Scope.Page 'ReturnSearch' -Enabled) $Filter
    Open-T10Ui $Scope.Page 'ReturnFind'
    $grid = Get-T10Ui $Scope.Page 'ReturnList' -Type ([Windows.Automation.ControlType]::DataGrid)
    $target = Wait-T10Ui {
        $pattern = $grid.GetCurrentPattern([Windows.Automation.GridPattern]::Pattern)
        for ($row = 0; $row -lt $pattern.Current.RowCount; $row++) {
            $cell = $pattern.GetItem($row,0)
            $value = $null
            if ($cell.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern,[ref]$value) -and
                $value.Current.Value -ceq $NumberOrDraftLabel) { return $cell }
        }
    } "return list row $NumberOrDraftLabel"
    $selection = $null
    if ($target.TryGetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern,[ref]$selection)) {
        $selection.Select()
    } else {
        $target.SetFocus()
    }
    $null = Wait-T10UiReturnList $Scope.Page
    Open-T10Ui $Scope.Page 'ReturnOpen'
    $editor = Get-T10UiWindow $Scope.ProcessId 'ReturnPost' $Scope.Caption -OwnerHandle $Scope.MainHandle
    $heading = if ($NumberOrDraftLabel -match '^Nháp #(\d+)$') {
        "Phiếu #$($Matches[1]) · Nháp"
    } else { "$NumberOrDraftLabel · Đã ghi sổ" }
    $null = Wait-T10Ui {
        Find-T10Ui $editor -Name $heading -Type ([Windows.Automation.ControlType]::Text)
    } "opened document heading $heading"
    $note = Get-T10Ui $editor 'ReturnNote'
    if ($note.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -cne $ExpectedNote) {
        throw 'Opened return does not match the expected QA note.'
    }
    $editor
}

function Set-T10AdvancedQuantity($Editor,[int]$ProcessId,[decimal]$Quantity) {
    Set-T10UiStep "Set return quantity to $Quantity"
    $grid = Get-T10Ui $Editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
    $pattern = $grid.GetCurrentPattern([Windows.Automation.GridPattern]::Pattern)
    $cell = Wait-T10Ui {
        for ($column = 0; $column -lt $pattern.Current.ColumnCount; $column++) {
            $candidate = $pattern.GetItem(0,$column)
            if ($candidate.Current.Name -like 'Lượng trả *') { return $candidate }
        }
    } 'Lượng trả cell'
    if ($cell.Current.ProcessId -ne $ProcessId -or $cell.Current.IsOffscreen -or -not $cell.Current.IsEnabled) {
        throw 'Unexpected quantity cell identity.'
    }
    $value = $cell.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern)
    if ($value.Current.IsReadOnly) { throw 'The QA quantity cell is read-only.' }
    $text = $Quantity.ToString([Globalization.CultureInfo]::InvariantCulture)
    $value.SetValue($text)
    $null = Wait-T10Ui { $value.Current.Value -ceq $text } 'quantity cell readback'
}

function Invoke-T10AdvancedConfirmation($Scope,$Editor,[long]$DraftId,[decimal]$Total,[decimal]$Debt,[decimal]$Refund,[switch]$Cancel) {
    $editorRoot = [T10E2e.Native]::GetAncestor([IntPtr]$Editor.Current.NativeWindowHandle,2)
    $buttonId = if ($Cancel) { 7 } else { 6 }
    $dialog = Wait-T10Ui {
        foreach ($handle in [T10E2e.Native]::Windows($Scope.ProcessId)) {
            if ($handle -eq $editorRoot -or [T10E2e.Native]::WindowTitle($handle) -cne $Scope.Caption -or
                -not (Test-T10UiOwner $handle $editorRoot)) { continue }
            $window = [Windows.Automation.AutomationElement]::FromHandle($handle)
            if ($window.Current.ProcessId -ne $Scope.ProcessId -or $window.Current.ClassName -cne '#32770') { continue }
            $message = Find-T10Ui $window '65535'
            $button = Find-T10Ui $window ([string]$buttonId) -Enabled
            if ($message -and $button -and $button.Current.ClassName -ceq 'Button') {
                return @{ Handle=$handle; Button=[IntPtr]$button.Current.NativeWindowHandle; Text=$message.Current.Name }
            }
        }
    } "owned confirmation for return #$DraftId"
    $amountText = ($dialog.Text -split ' qua quỹ ',2)[0]
    $confirmationNumbers = @([regex]::Matches($amountText,'[0-9][0-9.,]*') | ForEach-Object { [decimal]($_.Value -replace '[^0-9]') })
    $expectedNumbers = @([decimal]$DraftId,$Total,$Debt)
    if ($Refund -gt 0) { $expectedNumbers += $Refund }
    if (($confirmationNumbers -join ',') -cne ($expectedNumbers -join ',')) {
        throw "Confirmation does not match draft #$DraftId and expected amounts. Observed numbers: $($confirmationNumbers -join ', ')."
    }
    Set-T10UiStep "Verified confirmation for #$DraftId, total $Total, debt $Debt, refund $Refund, cancel=$Cancel"
    if ([T10E2e.Native]::GetDlgCtrlID($dialog.Button) -ne $buttonId -or
        -not [T10E2e.Native]::QueueButtonClick($dialog.Button,$dialog.Handle,$Scope.ProcessId)) {
        throw 'Unable to activate the verified confirmation button.'
    }
}
