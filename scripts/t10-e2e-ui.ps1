# Dot-sourced by verify-t10-desktop-e2e.ps1 in an interactive Windows session.
$shared = Join-Path (Split-Path (Get-Command dotnet -CommandType Application).Source) 'shared'
$desktopRuntime = Get-ChildItem (Join-Path $shared 'Microsoft.WindowsDesktop.App') -Directory |
    Where-Object Name -match '^10\.' | Sort-Object { [version]$_.Name } -Descending | Select-Object -First 1
if (-not $desktopRuntime) { throw 'Windows Desktop Runtime 10 is required for UI Automation.' }
foreach ($assembly in 'WindowsBase','UIAutomationTypes','UIAutomationClient','System.Windows.Forms','System.Windows.Forms.Primitives') {
    Add-Type -Path (Join-Path $desktopRuntime.FullName "$assembly.dll")
}
if (-not ('T10E2e.Native' -as [type])) {
    Add-Type @'
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
namespace T10E2e {
    public static class Native {
        private delegate bool EnumCallback(IntPtr hwnd, IntPtr context);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumCallback callback, IntPtr context);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", EntryPoint="PostMessageW")] private static extern bool PostMessage(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] private static extern int GetWindowText(IntPtr hwnd, StringBuilder text, int length);
        [DllImport("user32.dll")] public static extern IntPtr GetWindow(IntPtr hwnd, uint command);
        [DllImport("user32.dll")] public static extern IntPtr GetAncestor(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] public static extern int GetDlgCtrlID(IntPtr hwnd);
        public static string WindowTitle(IntPtr hwnd) {
            var text = new StringBuilder(512);
            GetWindowText(hwnd, text, text.Capacity);
            return text.ToString();
        }
        public static IntPtr[] Windows(uint processId) {
            var result = new List<IntPtr>();
            EnumWindows((hwnd, context) => {
                GetWindowThreadProcessId(hwnd, out uint pid);
                if (pid == processId && IsWindowVisible(hwnd)) result.Add(hwnd);
                return true;
            }, IntPtr.Zero);
            return result.ToArray();
        }
        public static Task InvokeAsync(Action invoke) => Task.Run(invoke);
        public static bool BelongsToProcess(IntPtr hwnd, uint processId) =>
            GetWindowThreadProcessId(hwnd, out uint pid) != 0 && pid == processId;
        public static bool QueueButtonClick(IntPtr hwnd, IntPtr root, uint processId) {
            return hwnd != IntPtr.Zero && root != IntPtr.Zero &&
                BelongsToProcess(hwnd, processId) &&
                GetAncestor(hwnd, 2) == root && IsWindowVisible(hwnd) && IsWindowEnabled(hwnd) &&
                PostMessage(hwnd, 0x00F5, IntPtr.Zero, IntPtr.Zero); // BM_CLICK
        }
        [DllImport("user32.dll")] public static extern bool IsHungAppWindow(IntPtr hwnd);
        [DllImport("user32.dll")] public static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll", EntryPoint="SendMessageTimeoutW", SetLastError=true)]
        public static extern IntPtr SendMessageTimeout(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam,
            uint flags, uint timeout, out IntPtr result);
    }
}
'@
}

function Complete-T10UiActions {
    for ($index = $script:t10UiActions.Count - 1; $index -ge 0; $index--) {
        $pending = $script:t10UiActions[$index]
        if (-not $pending.Task.IsCompleted) { continue }
        $script:t10UiActions.RemoveAt($index)
        try { $pending.Task.GetAwaiter().GetResult() }
        catch { throw "UI Automation Invoke failed for $($pending.Id) ($($_.Exception.GetType().Name))." }
    }
}

function Set-T10UiStep([string]$Step) {
    $script:t10UiStep = $Step
    $script:t10UiWait = $null
    "$(Get-Date -Format o) $Step" | Add-Content -LiteralPath (Join-Path $script:t10UiEvidenceFolder 'uia-steps.log')
}

function Wait-T10Ui($Check, [string]$Description) {
    $timer = [Diagnostics.Stopwatch]::StartNew()
    try {
        do {
            Complete-T10UiActions
            try { $result = & $Check; if ($result) { return $result } }
            catch [Windows.Automation.ElementNotAvailableException] {}
            Start-Sleep -Milliseconds 150
        } while ($timer.Elapsed.TotalSeconds -lt 12)
        throw "UI Automation timeout: $Description ($([math]::Round($timer.Elapsed.TotalSeconds, 2)) seconds)."
    } finally {
        $script:t10UiWait = @{ expected = $Description; elapsedSeconds = [math]::Round($timer.Elapsed.TotalSeconds, 2); timeoutSeconds = 12 }
    }
}

function Save-T10UiFailure {
    try {
        $process = Get-Process -Id $script:t10UiPid -ErrorAction SilentlyContinue
        $verified = $process -and $process.Path -ieq $script:t10UiExecutable
        $report = [ordered]@{
            pid = $script:t10UiPid; executable = $script:t10UiExecutable; verified = $verified
            lastStep = $script:t10UiStep; wait = $script:t10UiWait; windows = @()
            foregroundHandle = $null; focusedElement = $null
        }
        $reportPath = Join-Path $script:t10UiEvidenceFolder 'uia-failure.json'
        if ($verified) {
            foreach ($handle in [T10E2e.Native]::Windows($script:t10UiPid)) {
                $report.windows += [ordered]@{
                    handle = $handle.ToInt64(); title = [T10E2e.Native]::WindowTitle($handle)
                    ownerHandle = [T10E2e.Native]::GetWindow($handle, 4).ToInt64()
                    tree = [Collections.Generic.List[object]]::new(); treeTruncated = $false; treeError = $null
                }
            }
        }
        # Persist native evidence before consulting the UIA provider, which may
        # itself be blocked or unavailable when the failure is being captured.
        $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $reportPath
        if (-not $verified) { return }
        $foreground = [T10E2e.Native]::GetForegroundWindow()
        if ([T10E2e.Native]::BelongsToProcess($foreground,$script:t10UiPid)) {
            $report.foregroundHandle = $foreground.ToInt64()
            try {
                $focused = [Windows.Automation.AutomationElement]::FocusedElement
                if ($focused -and $focused.Current.ProcessId -eq $script:t10UiPid) {
                    $info = $focused.Current
                    $report.focusedElement = @{
                        handle = $info.NativeWindowHandle; automationId = $info.AutomationId
                        controlType = $info.ControlType.ProgrammaticName
                        name = if ($script:t10UiAuthenticated -and -not $info.IsPassword) { $info.Name } else { '[redacted]' }
                    }
                }
            } catch {
                $report.focusError = $_.Exception.GetBaseException().GetType().Name
            }
        }
        $walker = [Windows.Automation.TreeWalker]::RawViewWalker
        $passwordVisible = $false
        foreach ($window in $report.windows) {
            try {
                $root = [Windows.Automation.AutomationElement]::FromHandle([IntPtr]$window.handle)
                if ($root.Current.ProcessId -ne $script:t10UiPid) { throw 'QA window identity changed.' }
                $queue = [Collections.Generic.Queue[object]]::new()
                $queue.Enqueue(@{ Element = $root; Parent = -1 })
                $timer = [Diagnostics.Stopwatch]::StartNew()
                while ($queue.Count -and $window.tree.Count -lt 400 -and $timer.Elapsed.TotalSeconds -lt 2) {
                    $entry = $queue.Dequeue()
                    try {
                        $info = $entry.Element.Current
                        if ($info.ProcessId -ne $script:t10UiPid) { continue }
                        $passwordVisible = $passwordVisible -or ($info.IsPassword -and -not $info.IsOffscreen)
                        $name = if ($script:t10UiAuthenticated -and -not $info.IsPassword) { $info.Name } else { '[redacted]' }
                        $index = $window.tree.Count
                        $window.tree.Add([ordered]@{
                            parent = $entry.Parent; handle = $info.NativeWindowHandle; name = $name
                            automationId = $info.AutomationId; controlType = $info.ControlType.ProgrammaticName
                            isEnabled = $info.IsEnabled; isOffscreen = $info.IsOffscreen; className = $info.ClassName
                        })
                        $child = $walker.GetFirstChild($entry.Element)
                        while ($child -and $queue.Count -lt 400 -and $timer.Elapsed.TotalSeconds -lt 2) {
                            $queue.Enqueue(@{ Element = $child; Parent = $index })
                            $child = $walker.GetNextSibling($child)
                        }
                        if ($child) { $window.treeTruncated = $true }
                    } catch [Windows.Automation.ElementNotAvailableException] {}
                }
                $window.treeTruncated = $window.treeTruncated -or $queue.Count -gt 0
            } catch {
                $window.treeError = $_.Exception.GetBaseException().GetType().Name
            }
        }
        $report | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath $reportPath
        if (-not $script:t10UiAuthenticated -or $passwordVisible -or @($report.windows | Where-Object treeError).Count) { return }
        # Only draw known QA windows from a signed-in synthetic fixture. Never
        # copy desktop pixels or request the values of edit controls.
        foreach ($window in $report.windows) {
            $handle = [IntPtr]$window.handle
            if ($window.title -cnotin 'Quản lý bán hàng','Trả hàng bán','Trả hàng mua' -or
                -not [T10E2e.Native]::BelongsToProcess($handle,$script:t10UiPid) -or
                [T10E2e.Native]::IsHungAppWindow($handle)) { continue }
            $root = [Windows.Automation.AutomationElement]::FromHandle($handle)
            $bounds = $root.Current.BoundingRectangle
            if ($bounds.IsEmpty -or $bounds.Width -le 0 -or $bounds.Height -le 0) { continue }
            $bitmap = [Drawing.Bitmap]::new([int]$bounds.Width,[int]$bounds.Height)
            try {
                $graphics = [Drawing.Graphics]::FromImage($bitmap)
                try {
                    $dc = $graphics.GetHdc()
                    try { $printed = [T10E2e.Native]::PrintWindow($handle,$dc,2) }
                    finally { $graphics.ReleaseHdc($dc) }
                } finally { $graphics.Dispose() }
                if ($printed) { $bitmap.Save((Join-Path $script:t10UiEvidenceFolder "uia-failure-$($handle.ToInt64()).png"), [Drawing.Imaging.ImageFormat]::Png) }
            } finally { $bitmap.Dispose() }
        }
    } catch {
        "UI diagnostic capture stopped ($($_.Exception.GetType().Name))." |
            Add-Content -LiteralPath (Join-Path $script:t10UiEvidenceFolder 'uia-steps.log') -ErrorAction SilentlyContinue
    }
}

function Find-T10Ui($Parent,[string]$Id,[Windows.Automation.ControlType]$Type,[string]$Name,[switch]$Enabled) {
    $conditions = [Collections.Generic.List[Windows.Automation.Condition]]::new()
    $pidCondition = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ProcessIdProperty,$Parent.Current.ProcessId)
    $conditions.Add($pidCondition)
    if ($Id) { $conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::AutomationIdProperty,$Id)) }
    if ($Name) { $conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::NameProperty,$Name)) }
    if ($Type) { $conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::ControlTypeProperty,$Type)) }
    if ($Enabled) { $conditions.Add([Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsEnabledProperty,$true)) }
    $Parent.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.AndCondition]::new($conditions.ToArray())) |
        Where-Object { -not $_.Current.IsOffscreen } | Select-Object -First 1
}

function Get-T10Ui($Parent,[string]$Id,[switch]$Enabled,[Windows.Automation.ControlType]$Type) {
    Wait-T10Ui { Find-T10Ui $Parent $Id -Type $Type -Enabled:$Enabled } $Id
}

function Invoke-T10UiButton($Control,[string]$Id,$Scope) {
    if ($Control.Current.ProcessId -ne $script:t10UiPid -or
        $Control.Current.ControlType -ne [Windows.Automation.ControlType]::Button -or
        $Control.Current.IsOffscreen -or -not $Control.Current.IsEnabled) { throw "Unverified QA button: $Id" }
    if ($Id -in 'ReturnAdd','ReturnOpen','ReturnPost','ReturnClose') {
        # WinForms keeps UIA calls into this provider blocked while Invoke owns
        # the modal loop, even if Invoke runs on a separate thread.
        $root = [T10E2e.Native]::GetAncestor(([IntPtr]$Scope.Current.NativeWindowHandle), 2)
        if (-not [T10E2e.Native]::QueueButtonClick(([IntPtr]$Control.Current.NativeWindowHandle), $root, $script:t10UiPid)) {
            throw "Cannot queue native QA button activation for $Id."
        }
        return
    }
    $pattern = $Control.GetCurrentPattern([Windows.Automation.InvokePattern]::Pattern)
    $invoke = [Delegate]::CreateDelegate([Action], $pattern, 'Invoke')
    $script:t10UiActions.Add(@{ Id = $Id; Task = [T10E2e.Native]::InvokeAsync($invoke) })
}

function Open-T10Ui($Parent,[string]$Id) {
    Set-T10UiStep "Invoke $Id"
    Invoke-T10UiButton (Get-T10Ui $Parent $Id -Enabled -Type ([Windows.Automation.ControlType]::Button)) $Id -Scope $Parent
}

function Set-T10UiValue($Control,[string]$Text) {
    $Control.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).SetValue($Text)
}

function Test-T10UiOwner([IntPtr]$Handle,[IntPtr]$Owner) {
    $root = [T10E2e.Native]::GetAncestor($Handle, 2) # GA_ROOT, including a native child editor
    while ($root -ne [IntPtr]::Zero) {
        if ($root -eq $Owner) { return $true }
        $root = [T10E2e.Native]::GetWindow($root, 4) # GW_OWNER
    }
    return $false
}

function Get-T10UiWindow([int]$ProcessId,[string]$ChildId,[string]$WindowTitle,[IntPtr]$OwnerHandle = [IntPtr]::Zero) {
    $observedHandles = [Collections.Generic.HashSet[IntPtr]]::new()
    Wait-T10Ui {
        $handles = [T10E2e.Native]::Windows($ProcessId)
        $buttonType = [Windows.Automation.ControlType]::Button
        if ($OwnerHandle -ne [IntPtr]::Zero) { $handles = @($handles | Where-Object { Test-T10UiOwner $_ $OwnerHandle }) }
        if ($WindowTitle) {
            $titled = @($handles | Where-Object { [T10E2e.Native]::WindowTitle($_) -ceq $WindowTitle })
            foreach ($handle in $titled) {
                if ($observedHandles.Add($handle)) {
                    $nativeOwner = [T10E2e.Native]::GetWindow($handle,4).ToInt64()
                    "$(Get-Date -Format o) QA window '$WindowTitle' PID=$ProcessId HWND=$($handle.ToInt64()) owner=$nativeOwner" |
                        Add-Content -LiteralPath (Join-Path $script:t10UiEvidenceFolder 'uia-steps.log')
                }
                $item = [Windows.Automation.AutomationElement]::FromHandle($handle)
                if ($item.Current.ProcessId -eq $ProcessId -and (Find-T10Ui $item $ChildId -Type $buttonType)) { return $item }
            }
            if ($titled.Count) { return }
        }
        foreach ($handle in $handles) {
            $item = [Windows.Automation.AutomationElement]::FromHandle($handle)
            if ($item.Current.ProcessId -ne $ProcessId) { continue }
            if ($WindowTitle) {
                # A Window can also be hosted as an MDI child or below MainForm.
                $editor = Find-T10Ui $item 'ReturnEditor' -Type ([Windows.Automation.ControlType]::Window) -Name $WindowTitle
                if (-not $editor) { $editor = Find-T10Ui $item -Type ([Windows.Automation.ControlType]::Window) -Name $WindowTitle }
                $item = $editor
            }
            if ($item -and -not $item.Current.IsOffscreen -and (Find-T10Ui $item $ChildId -Type $buttonType)) { return $item }
        }
    } "QA window '$WindowTitle' containing Button $ChildId"
}

function Connect-T10DesktopUi([int]$ProcessId,[uri]$ApiUrl,[string]$Username,[SecureString]$Password,
    [string]$ExecutablePath,[string]$EvidenceFolder) {
    if ((Get-Process -Id $ProcessId).Path -ine $ExecutablePath) { throw 'Unexpected QA executable at UI connect.' }
    $script:t10UiPid = $ProcessId
    $script:t10UiExecutable = $ExecutablePath
    $script:t10UiEvidenceFolder = $EvidenceFolder
    $script:t10UiAuthenticated = $false
    $script:t10UiActions = [Collections.Generic.List[object]]::new()
    Set-T10UiStep 'Locate verified QA sign-in window'
    try {
    $login = Get-T10UiWindow $ProcessId 'SignInButton'
    Set-T10UiValue (Get-T10Ui $login 'ApiEndpoint' -Enabled -Type ([Windows.Automation.ControlType]::Edit)) $ApiUrl.AbsoluteUri.TrimEnd('/')
    Set-T10UiValue (Get-T10Ui $login 'Username' -Enabled -Type ([Windows.Automation.ControlType]::Edit)) $Username
    $passwordField = Get-T10Ui $login 'Password' -Enabled -Type ([Windows.Automation.ControlType]::Edit)
    if (-not $passwordField.Current.IsPassword -or $passwordField.Current.ProcessId -ne $ProcessId) {
        throw 'Could not verify the protected QA password control.'
    }
    $secretPtr = [Runtime.InteropServices.Marshal]::SecureStringToGlobalAllocUnicode($Password)
    try {
        $controlHandle = [IntPtr]$passwordField.Current.NativeWindowHandle
        if ($controlHandle -eq [IntPtr]::Zero) { throw 'QA password control does not expose a native handle.' }
        $setTextResult = [IntPtr]::Zero
        if ([T10E2e.Native]::SendMessageTimeout($controlHandle, 12, [IntPtr]::Zero, $secretPtr, 2, 3000, [ref]$setTextResult) -eq [IntPtr]::Zero -or
            $setTextResult -eq [IntPtr]::Zero) { throw 'QA password input rejected by the native control.' }
    } finally { [Runtime.InteropServices.Marshal]::ZeroFreeGlobalAllocUnicode($secretPtr) }
    Open-T10Ui $login 'SignInButton'
    $null = Get-T10UiWindow $ProcessId 'ReturnsNavigation'
    $script:t10UiAuthenticated = $true
    Set-T10UiStep 'QA MainForm ready'
    } catch {
        Save-T10UiFailure
        throw
    }
}

function Select-T10UiMatch($Parent,[string]$Fragment,[string]$Type) {
    $item = Wait-T10Ui {
        $Parent.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition) |
            Where-Object { $_.Current.ProcessId -eq $script:t10UiPid -and
                $_.Current.ControlType.ProgrammaticName -eq $Type -and $_.Current.Name.Contains($Fragment) } |
            Select-Object -First 1
    } "$Type matching synthetic case"
    $item.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern).Select()
}

function Select-T10UiCombo($Window,[string]$Id,[string]$Fragment) {
    $combo = Get-T10Ui $Window $Id -Enabled
    $expand = $combo.GetCurrentPattern([Windows.Automation.ExpandCollapsePattern]::Pattern)
    $expand.Expand()
    Select-T10UiMatch $combo $Fragment 'ControlType.ListItem'
    if ($expand.Current.ExpandCollapseState -eq [Windows.Automation.ExpandCollapseState]::Expanded) { $expand.Collapse() }
}

function Set-T10UiReturnQuantity($Window,$Grid,[int]$ProcessId,[int]$Quantity) {
    Set-T10UiStep 'Edit quantity in ReturnLines row 0 column 7'
    $row = 0
    $column = 7
    $target = Wait-T10Ui { $Grid.GetCurrentPattern([Windows.Automation.GridPattern]::Pattern).GetItem($row,$column) } 'return quantity cell'
    if ($Window.Current.ProcessId -ne $ProcessId -or $Grid.Current.ProcessId -ne $ProcessId -or
        $target.Current.ProcessId -ne $ProcessId -or $target.Current.IsOffscreen -or -not $target.Current.IsEnabled) {
        throw 'Unverified QA quantity cell.'
    }
    $value = $null
    if ($target.TryGetCurrentPattern([Windows.Automation.ValuePattern]::Pattern,[ref]$value) -and -not $value.Current.IsReadOnly) {
        $value.SetValue([string]$Quantity)
        $null = Wait-T10Ui { $value.Current.Value -ceq [string]$Quantity } 'quantity cell readback'
        return
    }
    $handle = [T10E2e.Native]::GetAncestor(([IntPtr]$Window.Current.NativeWindowHandle), 2)
    if (-not [T10E2e.Native]::BelongsToProcess($handle,$ProcessId)) { throw 'Unexpected QA editor for keyboard input.' }
    if ([T10E2e.Native]::GetForegroundWindow() -ne $handle) { $null = [T10E2e.Native]::SetForegroundWindow($handle) }
    $target.SetFocus()
    $focus = Wait-T10Ui {
        if ([T10E2e.Native]::GetForegroundWindow() -ne $handle) { return }
        $focused = [Windows.Automation.AutomationElement]::FocusedElement
        if (-not $focused -or $focused.Current.ProcessId -ne $ProcessId) { return }
        if ($focused.Equals($target)) { return $focused }
        $item = $null
        if ($focused.TryGetCurrentPattern([Windows.Automation.GridItemPattern]::Pattern,[ref]$item) -and
            $item.Current.Row -eq $row -and $item.Current.Column -eq $column -and $item.Current.ContainingGrid.Equals($Grid)) { $focused }
    } 'foreground QA editor and focused quantity cell'
    if ([T10E2e.Native]::GetForegroundWindow() -ne $handle -or
        -not [Windows.Automation.AutomationElement]::FocusedElement.Equals($focus)) { throw 'Expected QA quantity cell lost keyboard focus.' }
    [Windows.Forms.SendKeys]::SendWait("$Quantity{ENTER}")
}

function Test-T10UiAmount($Window,[string]$Id,[decimal]$Expected) {
    $null = Wait-T10Ui {
        $label = Find-T10Ui $Window $Id
        if ($label -and ($label.Current.Name -replace '[^0-9]','') -ceq [string]$Expected) { $label }
    } "$Id = $Expected"
}

function Wait-T10UiReturnList($Page) {
    Wait-T10Ui {
        $notice = Find-T10Ui $Page 'ReturnListNotice' -Type ([Windows.Automation.ControlType]::Text)
        if ($notice -and ($notice.Current.Name -eq 'Không tìm thấy phiếu trả hàng.' -or $notice.Current.Name -like 'Trang * phiếu')) {
            Find-T10Ui $Page 'ReturnRefresh' -Type ([Windows.Automation.ControlType]::Button) -Enabled
        }
    } 'loaded return list (ReturnListNotice and enabled ReturnRefresh)'
}

function Invoke-T10DesktopReturnUi([int]$ProcessId,[string]$Scenario,[string]$OriginNumber,[string]$CaseCode,
    [scriptblock]$Snapshot,[scriptblock]$Capture,[string]$EvidenceFolder) {
    $script:t10UiEvidenceFolder = $EvidenceFolder
    Set-T10UiStep "$Scenario SQL before"
    try {
    $sale = $Scenario -like 'Sale*'
    $hasCash = $Scenario -like '*Refund'
    $total = if ($sale) { 120000 } else { 100000 }
    $debt = if (-not $hasCash) { $total } elseif ($sale) { 60000 } else { 50000 }
    $outstanding = switch ($Scenario) { SaleDebt {240000}; SaleRefund {60000}; PurchaseDebt {500000}; PurchaseRefund {50000} }
    & $Snapshot before
    $main = Get-T10UiWindow $ProcessId 'ReturnsNavigation'
    $mainHandle = [IntPtr]$main.Current.NativeWindowHandle
    $tab = if ($sale) { 'SaleReturnTab' } else { 'PurchaseReturnTab' }
    $caption = if ($sale) { 'Trả hàng bán' } else { 'Trả hàng mua' }
    $tabType = [Windows.Automation.ControlType]::Tab
    $tabs = Find-T10Ui $main 'ReturnKinds' -Type $tabType
    if (-not $tabs) {
        Open-T10Ui $main 'ReturnsNavigation'
        $tabs = Get-T10Ui $main 'ReturnKinds' -Type $tabType
    }
    Set-T10UiStep "Select $tab"
    $pane = Wait-T10Ui {
        $candidate = Find-T10Ui $tabs $tab -Type ([Windows.Automation.ControlType]::TabItem)
        if ($candidate) { return $candidate }
        # The WinForms tab header can be virtual, with no AutomationId.
        Find-T10Ui $tabs -Name $caption -Type ([Windows.Automation.ControlType]::TabItem)
    } $tab
    $selection = $pane.GetCurrentPattern([Windows.Automation.SelectionItemPattern]::Pattern)
    if (-not $selection.Current.IsSelected) { $selection.Select() }
    $page = Wait-T10Ui {
        if (-not $selection.Current.IsSelected) { return }
        # WinForms exposes a virtual TabItem and a separate native Pane with
        # the same ID. ReturnPage itself exposes its HWND as the AutomationId.
        $candidate = Find-T10Ui $tabs $tab -Name $caption -Type ([Windows.Automation.ControlType]::Pane)
        if ($candidate -and (Find-T10Ui $candidate 'ReturnList' -Type ([Windows.Automation.ControlType]::DataGrid))) { $candidate }
    } "selected $tab and its visible Pane/ReturnList"
    Set-T10UiStep "Wait for $tab list to finish loading"
    $null = Wait-T10UiReturnList $page
    Open-T10Ui $page 'ReturnAdd'
    $editor = Get-T10UiWindow $ProcessId 'ReturnSave' $caption -OwnerHandle $mainHandle
    $editorWindow = [IntPtr]$editor.Current.NativeWindowHandle
    $editorOwner = [T10E2e.Native]::GetWindow($editorWindow, 4).ToInt64()
    Set-T10UiStep "Verified $caption editor and ReturnSave Button PID=$ProcessId HWND=$($editorWindow.ToInt64()) owner=$editorOwner"
    Set-T10UiValue (Get-T10Ui $editor 'ReturnOriginSearch' -Enabled) $CaseCode
    Open-T10Ui $editor 'ReturnFindOrigin'
    try { $null = Get-T10Ui $editor 'ReturnSelectOrigin' -Enabled }
    catch {
        $notice = Find-T10Ui $editor 'ReturnNotice'
        $entered = (Get-T10Ui $editor 'ReturnOriginSearch').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
        throw "Cannot select source $OriginNumber in $caption. Search matched input: $($entered -ceq $CaseCode). Notice: $($notice.Current.Name)"
    }
    Open-T10Ui $editor 'ReturnSelectOrigin'
    Set-T10UiValue (Get-T10Ui $editor 'ReturnNote' -Enabled) $CaseCode
    $null = Get-T10Ui $editor 'ReturnPreview' -Enabled
    $grid = Get-T10Ui $editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
    Set-T10UiReturnQuantity $editor $grid $ProcessId 2
    Open-T10Ui $editor 'ReturnPreview'
    Test-T10UiAmount $editor 'ReturnTotal' $total
    Test-T10UiAmount $editor 'ReturnOutstanding' $outstanding
    Test-T10UiAmount $editor 'ReturnDebtReduction' $debt
    Test-T10UiAmount $editor 'ReturnRefund' ($total-$debt)
    Open-T10Ui $editor 'ReturnSave'
    $null = Get-T10Ui $editor 'ReturnPost' -Enabled
    Open-T10Ui $editor 'ReturnClose'
    $null = Wait-T10UiReturnList $page
    Open-T10Ui $page 'ReturnOpen'
    $editor = Get-T10UiWindow $ProcessId 'ReturnPost' $caption -OwnerHandle $mainHandle
    $null = Get-T10Ui $editor 'ReturnPost' -Enabled
    if ((Get-T10Ui $editor 'ReturnNote').GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -cne $CaseCode) {
        throw 'The reopened draft does not match the synthetic QA case.'
    }
    Set-T10UiStep "$Scenario SQL draft from reopened UI"
    & $Snapshot draft
    Set-T10UiStep "$Scenario capture draft"
    & $Capture draft
    if ($hasCash) { Select-T10UiCombo $editor 'ReturnCash' $CaseCode }
    Open-T10Ui $editor 'ReturnPost'
    $editorHandle = [T10E2e.Native]::GetAncestor(([IntPtr]$editor.Current.NativeWindowHandle), 2)
    $confirmation = Wait-T10Ui {
        foreach ($handle in [T10E2e.Native]::Windows($ProcessId)) {
            if ($handle -eq $editorHandle -or [T10E2e.Native]::WindowTitle($handle) -cne $caption -or
                -not (Test-T10UiOwner $handle $editorHandle)) { continue }
            $window = [Windows.Automation.AutomationElement]::FromHandle($handle)
            if ($window.Current.ProcessId -ne $ProcessId -or $window.Current.ClassName -cne '#32770') { continue }
            $button = Find-T10Ui $window '6' -Type ([Windows.Automation.ControlType]::Button) -Enabled
            # The WinForms provider presents the native Button as Pane in an
            # owned Win32 MessageBox. IDYES is always 6 in this dialog.
            if (-not $button) { $button = Find-T10Ui $window '6' -Type ([Windows.Automation.ControlType]::Pane) -Enabled }
            if ($button -and $button.Current.ClassName -ceq 'Button') { return @{ Button = $button; Handle = $handle } }
        }
    } 'posting confirmation'
    Set-T10UiStep "Confirm posting in owned #32770 dialog HWND=$($confirmation.Handle.ToInt64()) with IDYES 6"
    $yesHandle = [IntPtr]$confirmation.Button.Current.NativeWindowHandle
    if ([T10E2e.Native]::GetDlgCtrlID($yesHandle) -ne 6 -or
        -not [T10E2e.Native]::QueueButtonClick($yesHandle, $confirmation.Handle, $ProcessId)) {
        throw 'Cannot queue IDYES activation in the verified QA confirmation dialog.'
    }
    $null = Wait-T10Ui {
        $notice = Find-T10Ui $editor 'ReturnNotice'
        if ($notice -and $notice.Current.Name -like 'Đã ghi sổ phiếu*') { $notice }
    } 'successful post'
    Set-T10UiStep "$Scenario SQL posted"
    & $Snapshot posted
    Set-T10UiStep "$Scenario capture posted"
    & $Capture posted
    Open-T10Ui $editor 'ReturnClose'
    $null = Wait-T10UiReturnList $page
    Open-T10Ui $page 'ReturnOpen'
    $editor = Get-T10UiWindow $ProcessId 'ReturnPost' $caption -OwnerHandle $mainHandle
    $post = Get-T10Ui $editor 'ReturnPost'
    $save = Get-T10Ui $editor 'ReturnSave'
    $note = Get-T10Ui $editor 'ReturnNote'
    if ($post.Current.IsEnabled -or $save.Current.IsEnabled -or $note.Current.IsEnabled) {
        throw 'Posted return is editable.'
    }
    if ($note.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value -cne $CaseCode) {
        throw 'The reopened posted return does not match the synthetic QA case.'
    }
    Set-T10UiStep "$Scenario SQL read-only lookup"
    & $Snapshot lookup
    Set-T10UiStep "$Scenario capture lookup"
    & $Capture lookup
    Open-T10Ui $editor 'ReturnClose'
    $null = Wait-T10UiReturnList $page
    Set-T10UiStep "$Scenario UI lookup finished"
    } catch {
        Save-T10UiFailure
        throw
    }
}
