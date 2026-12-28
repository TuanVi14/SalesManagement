#Requires -Version 7.4
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$folder = Join-Path (Resolve-Path (Join-Path $PSScriptRoot '..')).Path 'artifacts/t08-screenshots'
$results = foreach ($stage in @('list','unit-conversion','discount','draft','posted')) {
    $png = Join-Path $folder "t08-real-purchase-$stage.png"
    $json = [IO.Path]::ChangeExtension($png,'.json')
    if (-not (Test-Path -LiteralPath $png -PathType Leaf) -or -not (Test-Path -LiteralPath $json -PathType Leaf)) {
        [pscustomobject]@{Stage=$stage;Status='NOT RUN';Details='Missing PNG/JSON'}; continue
    }
    try {
        $m = Get-Content -Raw -LiteralPath $json | ConvertFrom-Json
        $screenWidth = [int]$m.screenBounds.Right - [int]$m.screenBounds.Left
        $screenHeight = [int]$m.screenBounds.Bottom - [int]$m.screenBounds.Top
        $width = [int]$m.windowBounds.Right - [int]$m.windowBounds.Left
        $height = [int]$m.windowBounds.Bottom - [int]$m.windowBounds.Top
        $bytes = [IO.File]::ReadAllBytes($png)
        if ($bytes.Length -lt 33 -or [Convert]::ToHexString($bytes[0..7]) -ne '89504E470D0A1A0A' -or [Text.Encoding]::ASCII.GetString($bytes,12,4) -ne 'IHDR') { throw 'Invalid PNG header.' }
        $w = ([uint64]$bytes[16] * 16777216 + [uint64]$bytes[17] * 65536 + [uint64]$bytes[18] * 256 + [uint64]$bytes[19])
        $h = ([uint64]$bytes[20] * 16777216 + [uint64]$bytes[21] * 65536 + [uint64]$bytes[22] * 256 + [uint64]$bytes[23])
        if ($m.stage -ne $stage -or $m.source -ne 'Physical screen; foreground published Desktop window' -or $screenWidth -ne 1366 -or $screenHeight -ne 768 -or $m.deviceDpi -ne 96 -or $m.scalePercent -ne 100 -or $width -le 0 -or $height -le 0 -or $w -ne $width -or $h -ne $height -or $m.windowBounds.Left -lt $m.screenBounds.Left -or $m.windowBounds.Right -gt $m.screenBounds.Right -or $m.windowBounds.Top -lt $m.screenBounds.Top -or $m.windowBounds.Bottom -gt $m.screenBounds.Bottom) { throw "Expected 1366x768, 96 DPI/100%, matching window PNG; found ${screenWidth}x${screenHeight}, DPI $($m.deviceDpi), PNG ${w}x${h}." }
        [pscustomobject]@{Stage=$stage;Status='PASS metadata';Details="1366x768, 96 DPI, PNG ${w}x${h}"}
    } catch { [pscustomobject]@{Stage=$stage;Status='FAIL';Details=$_.Exception.Message} }
}
$results | Format-Table -AutoSize
if (@($results | Where-Object Status -ne 'PASS metadata').Count) { throw 'Evidence missing or metadata invalid.' }
Write-Host 'All metadata checks PASS. Inspect every image for the correct stage, readable layout and QA-only contents before acceptance.'
