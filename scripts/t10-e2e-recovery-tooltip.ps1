if (-not ('T10E2e.Pointer' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;
namespace T10E2e {
    public static class Pointer {
        [StructLayout(LayoutKind.Sequential)]
        public struct Point { public int X; public int Y; }
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out Point point);
        [DllImport("user32.dll")] public static extern bool SetCursorPos(int x, int y);
    }
}
'@
}

function Invoke-T10RecoveryTooltip($Context) {
    $seed = New-T10E2eScenarioSeed $Context.Session 'SaleDebt' $Context.CaseCode
    $before = Save-T10AdvancedSnapshot $Context $seed 'before-hover'
    $scope = Open-T10AdvancedReturnPage $Context.ProcessId 'sale'
    $editor = New-T10AdvancedReturnEditor $scope $seed.OriginNumber $Context.CaseCode
    $handle = [IntPtr]$editor.Current.NativeWindowHandle
    $grid = Get-T10Ui $editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
    $cell = $grid.GetCurrentPattern([Windows.Automation.GridPattern]::Pattern).GetItem(0,0)
    $cellName = $cell.Current.Name
    if ($cell.Current.ProcessId -ne $Context.ProcessId -or $cellName -notlike 'Hàng theo hóa đơn gốc *') {
        throw 'Unable to verify the product cell for tooltip evidence.'
    }
    $text = $cell.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
    if ($text -cnotlike "$($Context.CaseCode) · Sản phẩm giả lập*") { throw 'Wrong product marker for the tooltip test.' }
    $expected = "$text · kho #$($seed.WarehouseId)"
    $old = [T10E2e.Pointer+Point]::new()
    if (-not [T10E2e.Pointer]::GetCursorPos([ref]$old)) { throw 'Cannot read pointer position.' }
    $null = [T10E2e.Native]::SetForegroundWindow($handle)
    $null = Wait-T10Ui { [T10E2e.Native]::GetForegroundWindow() -eq $handle } 'foreground verified tooltip editor'
    $point = $cell.GetClickablePoint()
    $hit = [Windows.Automation.AutomationElement]::FromPoint($point)
    if (-not $hit.Equals($cell) -or $hit.Current.ProcessId -ne $Context.ProcessId -or
        [T10E2e.Native]::GetForegroundWindow() -ne $handle) { throw 'Tooltip hover point is outside the verified QA product cell.' }
    $x = [int]$point.X
    $y = [int]$point.Y
    try {
        Set-T10UiStep 'Hover only the verified product cell'
        if (-not [T10E2e.Pointer]::SetCursorPos($x,$y)) { throw 'Unable to hover the verified product cell.' }
        $tip = Wait-T10Ui {
            foreach ($tipHandle in [T10E2e.Native]::Windows($Context.ProcessId)) {
                if ($tipHandle -eq $handle) { continue }
                $item = [Windows.Automation.AutomationElement]::FromHandle($tipHandle)
                $info = $item.Current
                if ($info.ProcessId -eq $Context.ProcessId -and -not $info.IsOffscreen -and $info.ClassName -like '*tooltips_class32*' -and
                    ($info.Name -ceq $expected -or [T10E2e.Native]::WindowTitle($tipHandle) -ceq $expected)) { return $item }
            }
        } 'visible QA tooltip with complete product name and warehouse'
        Save-T10VerifiedWindow $tip $Context.ProcessId $Context.DesktopExe $Context.EvidenceFolder 'product-tooltip'
    } finally {
        $current = [T10E2e.Pointer+Point]::new()
        if ([T10E2e.Pointer]::GetCursorPos([ref]$current) -and $current.X -eq $x -and $current.Y -eq $y) {
            $null = [T10E2e.Pointer]::SetCursorPos($old.X,$old.Y)
        }
    }
    $after = Save-T10AdvancedSnapshot $Context $seed 'after-hover'
    Assert-T10AdvancedSnapshotEqual $before $after
    Open-T10Ui $editor 'ReturnClose'
    $null = Wait-T10UiReturnList $scope.Page
    'The published Desktop tooltip showed the full synthetic product name and warehouse, with no SQL changes.'
}
