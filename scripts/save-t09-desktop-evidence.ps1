#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^SalesManagement_T04_T(?:09|10)_[0-9]{17}$')][string]$Database,
    [Parameter(Mandatory)]
    [ValidateSet('list','unit-conversion','discount','draft','posted','lookup','recovered','resize','permission')]
    [string]$Stage,
    [ValidateRange(2,30)]
    [int]$DelaySeconds = 5,
    [ValidateSet('T09', 'T10')][string]$QaSuite = 'T09',
    [ValidateSet('sale','purchase')][string]$ReturnKind = 'sale'
)
$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'Windows is required.' }
$suite = $QaSuite.ToUpperInvariant()
if ($Database -cnotmatch "\ASalesManagement_T04_${suite}_[0-9]{17}\z") {
    throw 'Fixture database must match the selected QA suite.'
}
$suitePath = $suite.ToLowerInvariant()
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$exe = (Resolve-Path (Join-Path $root "artifacts/publish/$suitePath/desktop/SalesManagement.Desktop.exe")).Path
$folder = Join-Path $root "artifacts/$suitePath-desktop-qa/$Database"
$feature = if ($suite -eq 'T09') { 'sale' } else { "return-$ReturnKind" }
$png = Join-Path $folder "$suitePath-real-$feature-$([datetime]::UtcNow.ToString('yyyyMMdd_HHmmss_fff'))-$Stage.png"
$metrics = [IO.Path]::ChangeExtension($png, '.json')
if ((Test-Path -LiteralPath $png) -or (Test-Path -LiteralPath $metrics)) { throw 'Evidence already exists; archive it before taking a new capture.' }
Add-Type -AssemblyName System.Drawing.Common
if (-not ('T09Capture.Native' -as [type])) {
    Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
using System.Text;
namespace T09Capture {
    public static class Native {
        [StructLayout(LayoutKind.Sequential)] public struct Rect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] public struct MonitorInfo { public int Size; public Rect Monitor, Work; public uint Flags; }
        [DllImport("user32.dll")] public static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] public static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] public static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern int GetWindowText(IntPtr h, StringBuilder s, int n);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Rect r);
        [DllImport("dwmapi.dll")] public static extern int DwmGetWindowAttribute(IntPtr h, uint attribute, out Rect r, int size);
        [DllImport("user32.dll")] public static extern uint GetDpiForWindow(IntPtr h);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint flags);
        [DllImport("user32.dll")] public static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    }
}
'@
}
Write-Host "Within $DelaySeconds seconds, focus the published QA $feature $Stage window. Do not show login, credentials or unrelated data."
Start-Sleep -Seconds $DelaySeconds
$previous = [T09Capture.Native]::SetThreadDpiAwarenessContext([IntPtr](-4))
if ($previous -eq [IntPtr]::Zero) { throw 'Cannot measure physical DPI.' }
try {
    $window = [T09Capture.Native]::GetForegroundWindow()
    [uint32]$windowPid = 0
    $null = [T09Capture.Native]::GetWindowThreadProcessId($window, [ref]$windowPid)
    $actual = (Get-Process -Id $windowPid).Path
    if ($actual -ne $exe) { throw 'Foreground is not the expected published Desktop executable.' }
    $launchFile = Get-ChildItem -LiteralPath $folder -File -Filter 'launch-*.json' |
        Sort-Object Name -Descending | Select-Object -First 1
    if (-not $launchFile) { throw 'Verified launch evidence is required.' }
    $launch = Get-Content -LiteralPath $launchFile.FullName -Raw | ConvertFrom-Json
    if ($launch.database -ne $Database -or $launch.desktopPid -ne $windowPid) {
        throw 'Foreground does not belong to the verified QA Desktop launch.'
    }
    $title = [Text.StringBuilder]::new(250)
    $null = [T09Capture.Native]::GetWindowText($window, $title, $title.Capacity)
    $expected = if ($Stage -in @('list','permission')) { 'Quản lý bán hàng' }
    elseif ($suite -eq 'T09') { 'Hóa đơn bán hàng' }
    elseif ($ReturnKind -eq 'sale') { 'Trả hàng bán' }
    else { 'Trả hàng mua' }
    if ($title.ToString() -cne $expected) { throw 'Unexpected title; no capture taken.' }
    $rect = [T09Capture.Native+Rect]::new()
    if (-not [T09Capture.Native]::GetWindowRect($window, [ref]$rect)) { throw 'Cannot get window bounds.' }
    $frame = [T09Capture.Native+Rect]::new()
    if ([T09Capture.Native]::DwmGetWindowAttribute($window, 9, [ref]$frame, [Runtime.InteropServices.Marshal]::SizeOf($frame)) -eq 0) {
        $rect = $frame
    }
    $info = [T09Capture.Native+MonitorInfo]::new()
    $info.Size = [Runtime.InteropServices.Marshal]::SizeOf($info)
    if (-not [T09Capture.Native]::GetMonitorInfo([T09Capture.Native]::MonitorFromWindow($window, 2), [ref]$info)) { throw 'Cannot get monitor bounds.' }
    $dpi = [T09Capture.Native]::GetDpiForWindow($window)
    if ($dpi -eq 0) { throw 'Cannot get window DPI.' }
    $width = $rect.Right - $rect.Left
    $height = $rect.Bottom - $rect.Top
    if ($width -le 0 -or $height -le 0 -or $rect.Left -lt $info.Monitor.Left -or $rect.Top -lt $info.Monitor.Top -or
        $rect.Right -gt $info.Monitor.Right -or $rect.Bottom -gt $info.Monitor.Bottom) { throw 'Window is not fully on one monitor.' }
    New-Item -ItemType Directory -Force -Path $folder | Out-Null
    $bitmap = [Drawing.Bitmap]::new($width,$height)
    try {
        $graphics = [Drawing.Graphics]::FromImage($bitmap)
        try { $graphics.CopyFromScreen($rect.Left,$rect.Top,0,0,$bitmap.Size) }
        finally { $graphics.Dispose() }
        if ([T09Capture.Native]::GetForegroundWindow() -ne $window) { throw 'Foreground changed; no evidence saved.' }
        $bitmap.Save($png, [Drawing.Imaging.ImageFormat]::Png)
    } finally { $bitmap.Dispose() }
    @{
        stage = $Stage; database = $Database; launchEvidence = $launchFile.Name
        capturedAt = (Get-Date).ToString('o'); source = 'Physical screen; foreground published Desktop window'
        screenBounds = $info.Monitor; workingArea = $info.Work; windowBounds = $rect
        deviceDpi = $dpi; scalePercent = $dpi * 100 / 96
    } | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $metrics -Encoding utf8
    Write-Host "Saved: $png; metrics: $metrics"
} finally { $null = [T09Capture.Native]::SetThreadDpiAwarenessContext($previous) }
