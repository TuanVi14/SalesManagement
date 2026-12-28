if (-not ('T10E2e.CaptureDisplay' -as [type])) {
    Add-Type @'
using System;
using System.Runtime.InteropServices;
namespace T10E2e {
    public static class CaptureDisplay {
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    }
}
'@
}

function Save-T10VerifiedWindow($Window,[int]$ProcessId,[string]$ExecutablePath,[string]$Folder,
    [ValidatePattern('\A[a-zA-Z0-9-]+\z')][string]$Stage) {
    $handle = [IntPtr]$Window.Current.NativeWindowHandle
    if ($Window.Current.IsOffscreen -or $Window.Current.ProcessId -ne $ProcessId -or
        -not [T10E2e.Native]::BelongsToProcess($handle,$ProcessId) -or
        (Get-Process -Id $ProcessId).Path -ine $ExecutablePath -or [T10E2e.Native]::IsHungAppWindow($handle)) {
        throw 'Cannot capture an unverified or unavailable QA window.'
    }
    $password = [Windows.Automation.PropertyCondition]::new([Windows.Automation.AutomationElement]::IsPasswordProperty,$true)
    if ($Window.FindFirst([Windows.Automation.TreeScope]::Descendants,$password)) {
        throw 'Cannot capture a QA window containing a protected input.'
    }
    $priorDpi = [T10E2e.CaptureDisplay]::SetThreadDpiAwarenessContext([IntPtr](-4))
    if ($priorDpi -eq [IntPtr]::Zero) { throw 'Unable to set the capture thread DPI context.' }
    try {
        $dpi = [T10E2e.CaptureDisplay]::GetDpiForWindow($handle)
        $screen = [Windows.Forms.Screen]::FromHandle($handle)
        $bounds = $Window.Current.BoundingRectangle
        if ($dpi -eq 0 -or $bounds.IsEmpty -or $bounds.Width -le 0 -or $bounds.Height -le 0) {
            throw 'Unable to verify QA window dimensions or DPI.'
        }
        $stamp = [datetime]::UtcNow.ToString('yyyyMMdd_HHmmss_fff')
        $path = Join-Path $Folder "window-$stamp-$Stage.png"
        $bitmap = [Drawing.Bitmap]::new([int]$bounds.Width,[int]$bounds.Height)
        try {
            $graphics = [Drawing.Graphics]::FromImage($bitmap)
            try {
                $dc = $graphics.GetHdc()
                try { $drawn = [T10E2e.Native]::PrintWindow($handle,$dc,2) }
                finally { $graphics.ReleaseHdc($dc) }
            } finally { $graphics.Dispose() }
            if (-not $drawn -or -not [T10E2e.Native]::BelongsToProcess($handle,$ProcessId)) {
                throw 'Verified QA window capture failed.'
            }
            $bitmap.Save($path,[Drawing.Imaging.ImageFormat]::Png)
        } finally { $bitmap.Dispose() }
        @{
            capturedAt=[datetime]::UtcNow; source='PrintWindow on the verified published Desktop HWND'
            stage=$Stage; pid=$ProcessId; handle=$handle.ToInt64(); title=$Window.Current.Name; deviceDpi=$dpi
            scalePercent=[math]::Round(100 * $dpi / 96); monitor=$screen.DeviceName
            screenBounds=$screen.Bounds; workingArea=$screen.WorkingArea
            windowBounds=@{ left=$bounds.Left; top=$bounds.Top; width=$bounds.Width; height=$bounds.Height }
        } | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath ([IO.Path]::ChangeExtension($path,'.json'))
    } finally { $null = [T10E2e.CaptureDisplay]::SetThreadDpiAwarenessContext($priorDpi) }
}
