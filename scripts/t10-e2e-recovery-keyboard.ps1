if (-not ('T10E2e.KeyboardWindow' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;
namespace T10E2e {
    public static class KeyboardWindow {
        [DllImport("user32.dll", SetLastError=true)]
        public static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    }
}
'@
}

function Send-T10RecoveryKey($Window,[int]$ProcessId,[string]$Keys) {
    $handle = [IntPtr]$Window.Current.NativeWindowHandle
    if (-not [T10E2e.Native]::BelongsToProcess($handle,$ProcessId)) { throw 'Unexpected QA keyboard target.' }
    if ([T10E2e.Native]::GetForegroundWindow() -ne $handle) {
        $null = [T10E2e.Native]::SetForegroundWindow($handle)
    }
    $null = Wait-T10Ui {
        $focus = [Windows.Automation.AutomationElement]::FocusedElement
        if ([T10E2e.Native]::GetForegroundWindow() -eq $handle -and $focus -and $focus.Current.ProcessId -eq $ProcessId) { $focus }
    } 'foreground QA editor keyboard focus'
    if ([T10E2e.Native]::GetForegroundWindow() -ne $handle) { throw 'QA editor lost foreground before keyboard input.' }
    Set-T10UiStep "Send verified QA keyboard shortcut $Keys"
    [Windows.Forms.SendKeys]::SendWait($Keys)
}

function Set-T10RecoveryEditorSize($Context,$Editor,[bool]$Small) {
    $w = [IntPtr]$Editor.Current.NativeWindowHandle
    if (-not [T10E2e.Native]::BelongsToProcess($w,$Context.ProcessId)) { throw 'Unexpected QA resize target.' }
    $previousDpi = [T10E2e.CaptureDisplay]::SetThreadDpiAwarenessContext([IntPtr](-4))
    if ($previousDpi -eq [IntPtr]::Zero) { throw 'Unable to verify the window DPI context.' }
    try {
        $area = [Windows.Forms.Screen]::FromHandle($w).WorkingArea
        $dpi = [T10E2e.CaptureDisplay]::GetDpiForWindow($w)
        if ($dpi -eq 0) { throw 'QA editor DPI was not available.' }
        $scale = $dpi / 96
        $requested = if ($Small) { @(850,590) } else { @(1250,780) }
        $width = [int][math]::Min($area.Width - 32,$requested[0] * $scale)
        $height = [int][math]::Min($area.Height - 32,$requested[1] * $scale)
        if ($width -lt 670 * $scale -or $height -lt 475 * $scale) { throw 'Monitor work area cannot contain the QA editor minimum.' }
        $x = $area.Left + [int](($area.Width - $width) / 2)
        $y = $area.Top + [int](($area.Height - $height) / 2)
        # SWP_NOZORDER | SWP_NOACTIVATE | SWP_ASYNCWINDOWPOS
        if (-not [T10E2e.KeyboardWindow]::SetWindowPos($w,[IntPtr]::Zero,$x,$y,$width,$height,0x4014)) {
            throw 'Cannot resize the verified QA editor.'
        }
        $bounds = Wait-T10Ui {
            $rect = $Editor.Current.BoundingRectangle
            if ([math]::Abs($rect.Width - $width) -le 3 -and [math]::Abs($rect.Height - $height) -le 3 -and
                $rect.Left -ge $area.Left -and $rect.Right -le $area.Right -and
                $rect.Top -ge $area.Top -and $rect.Bottom -le $area.Bottom) { $rect }
        } "editor bounds inside the monitor working area at ${width}x${height}"
        foreach ($id in 'ReturnOriginSearch','ReturnPreview','ReturnNote','ReturnLines','ReturnSave','ReturnPost','ReturnClose') {
            $control = Get-T10Ui $Editor $id
            $rect = $control.Current.BoundingRectangle
            if ($control.Current.ProcessId -ne $Context.ProcessId -or $control.Current.IsOffscreen -or $rect.IsEmpty -or
                $rect.Left -lt $bounds.Left -or $rect.Top -lt $bounds.Top -or $rect.Right -gt $bounds.Right -or
                $rect.Bottom -gt $bounds.Bottom) { throw "$id is not fully within the resized QA editor." }
        }
        $stage = if ($Small) { 'resize-small' } else { 'resize-large' }
        Save-T10VerifiedWindow $Editor $Context.ProcessId $Context.DesktopExe $Context.EvidenceFolder $stage
        @{ Width=$bounds.Width; Height=$bounds.Height; Dpi=$dpi }
    } finally {
        $null = [T10E2e.CaptureDisplay]::SetThreadDpiAwarenessContext($previousDpi)
    }
}

function Get-T10RecoveryDefaultNo($Scope,$Editor,[long]$DraftId) {
    $editorRoot = [IntPtr]$Editor.Current.NativeWindowHandle
    $result = Wait-T10Ui {
        foreach ($handle in [T10E2e.Native]::Windows($Scope.ProcessId)) {
            if ($handle -eq $editorRoot -or -not (Test-T10UiOwner $handle $editorRoot)) { continue }
            $dialog = [Windows.Automation.AutomationElement]::FromHandle($handle)
            if ($dialog.Current.ProcessId -ne $Scope.ProcessId -or $dialog.Current.ClassName -cne '#32770') { continue }
            $label = Find-T10Ui $dialog '65535'
            $no = Find-T10Ui $dialog '7' -Enabled
            if ($label -and $no -and $no.Current.ClassName -ceq 'Button') {
                return @{ Dialog=$dialog; Handle=$handle; Text=$label.Current.Name; No=[IntPtr]$no.Current.NativeWindowHandle }
            }
        }
    } 'owned posting confirmation and No button'
    $default = [IntPtr]::Zero
    # DM_GETDEFID returns DC_HASDEFID in the high word and the control ID in the low word.
    $sent = [T10E2e.Native]::SendMessageTimeout($result.Handle,0x0400,[IntPtr]::Zero,[IntPtr]::Zero,2,2000,[ref]$default)
    $expected = "Ghi sổ phiếu #${DraftId}?"
    $numbers = @([regex]::Matches($result.Text,'[0-9][0-9.,]*') | ForEach-Object { $_.Value -replace '[^0-9]' })
    if ($sent -eq [IntPtr]::Zero -or $default.ToInt64() -ne 0x534B0007 -or
        [T10E2e.Native]::GetDlgCtrlID($result.No) -ne 7 -or -not $result.Text.StartsWith($expected,[StringComparison]::Ordinal) -or
        ($numbers -join ',') -cne "$DraftId,120000,120000") {
        throw 'Unexpected posting confirmation contents or default button.'
    }
    $result
}

function Invoke-T10RecoveryKeyboard {
    param([Parameter(Mandatory)]$Context)
    if ($Context.Case -ne 'ResizeKeyboardConfirmation') { throw 'Unsupported keyboard recovery case.' }
    $seed = New-T10E2eScenarioSeed -Session $Context.Session -Scenario SaleDebt -CaseCode $Context.CaseCode
    $scope = Open-T10AdvancedReturnPage $Context.ProcessId 'sale'
    $editor = New-T10AdvancedReturnEditor $scope $seed.OriginNumber $Context.CaseCode
    $small = Set-T10RecoveryEditorSize $Context $editor $true
    $large = Set-T10RecoveryEditorSize $Context $editor $false
    if ($large.Width -le $small.Width -or $large.Height -le $small.Height) { throw 'Distinct small and large layout were not exercised.' }

    Send-T10RecoveryKey $editor $Context.ProcessId '{F2}'
    $null = Wait-T10Ui {
        $focus = [Windows.Automation.AutomationElement]::FocusedElement
        $focus.Current.ProcessId -eq $Context.ProcessId -and $focus.Current.AutomationId -ceq 'ReturnOriginSearch'
    } 'F2 focuses source search'
    Send-T10RecoveryKey $editor $Context.ProcessId '{TAB}'
    $next = Wait-T10Ui {
        $focus = [Windows.Automation.AutomationElement]::FocusedElement
        if ($focus.Current.ProcessId -eq $Context.ProcessId -and $focus.Current.AutomationId -ceq 'ReturnOriginChoice') { $focus }
        elseif ($focus.Current.ProcessId -eq $Context.ProcessId -and $focus.Current.AutomationId -ceq 'ReturnFindOrigin') { $focus }
    } 'Tab advances to the next source control'
    Send-T10RecoveryKey $editor $Context.ProcessId '+{TAB}'
    $null = Wait-T10Ui {
        $focus = [Windows.Automation.AutomationElement]::FocusedElement
        $focus.Current.ProcessId -eq $Context.ProcessId -and $focus.Current.AutomationId -ceq 'ReturnOriginSearch'
    } 'Shift+Tab returns to source search'
    Set-T10UiStep "F2 and Tab navigation verified through $($next.Current.AutomationId)"

    Set-T10AdvancedQuantity $editor $Context.ProcessId 2
    Open-T10Ui $editor 'ReturnPreview'
    Test-T10UiAmount $editor 'ReturnTotal' 120000
    $null = Get-T10Ui $editor 'ReturnSave' -Enabled
    Send-T10RecoveryKey $editor $Context.ProcessId '^s'
    $saved = Wait-T10AdvancedNotice $editor 'Đã lưu nháp #*'
    if ($saved -notmatch '#([0-9]+)') { throw 'Ctrl+S did not identify a draft.' }
    $draftId = [long]$Matches[1]
    $before = Save-T10AdvancedSnapshot $Context $seed 'before-cancel' -DraftId $draftId
    if ($before.docStatus -ne 0 -or $before.docTotal -ne 120000 -or $before.docPostKeys -ne 0) {
        throw 'Unexpected persisted draft after Ctrl+S.'
    }
    Save-T10VerifiedWindow $editor $Context.ProcessId $Context.DesktopExe $Context.EvidenceFolder 'shortcut-saved'
    $null = Get-T10Ui $editor 'ReturnPost' -Enabled
    Send-T10RecoveryKey $editor $Context.ProcessId '^{ENTER}'
    $dialog = Get-T10RecoveryDefaultNo $scope $editor $draftId
    Set-T10UiStep 'Ctrl+Enter opened the owned confirmation with default No (ID 7)'
    Save-T10VerifiedWindow $dialog.Dialog $Context.ProcessId $Context.DesktopExe $Context.EvidenceFolder 'confirmation-default-no'
    if (-not [T10E2e.Native]::QueueButtonClick($dialog.No,$dialog.Handle,$Context.ProcessId)) {
        throw 'Cannot activate verified No button.'
    }
    $null = Wait-T10AdvancedNotice $editor 'Chưa ghi sổ. Phiếu vẫn là nháp.'
    $after = Save-T10AdvancedSnapshot $Context $seed 'after-cancel' -DraftId $draftId
    Assert-T10AdvancedSnapshotEqual $before $after
    Save-T10VerifiedWindow $editor $Context.ProcessId $Context.DesktopExe $Context.EvidenceFolder 'cancelled'
    Open-T10Ui $editor 'ReturnClose'
    return "QA editor resized to $($small.Width)x$($small.Height) and $($large.Width)x$($large.Height) at $($small.Dpi) DPI. F2, Tab, Shift+Tab, Ctrl+S and Ctrl+Enter verified. Confirmation displayed 120000 VND return and debt reduction with native default No. Cancel preserved all SQL metrics."
}
