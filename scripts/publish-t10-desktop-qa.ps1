#Requires -Version 7.4
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) { throw 'Windows is required.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stamp = [datetime]::UtcNow.ToString('yyyyMMdd_HHmmss_fff')
$results = Join-Path $root 'artifacts/test-results'
$null = [IO.Directory]::CreateDirectory($results)

Push-Location $root
try {
    & dotnet build SalesManagement.sln -c Release -m:1 -nr:false |
        Tee-Object -FilePath (Join-Path $results "t10-desktop-release-$stamp.log")
    if ($LASTEXITCODE -ne 0) { throw 'T10 Release build failed. Publish not started.' }

    foreach ($entry in @(@{ Project = 'Api'; Output = 'api' }, @{ Project = 'Desktop'; Output = 'desktop' })) {
        & dotnet publish "SalesManagement.$($entry.Project)" -c Release -r win-x64 --self-contained false `
            -o "artifacts/publish/t10/$($entry.Output)" -m:1 -nr:false |
            Tee-Object -FilePath (Join-Path $results "t10-desktop-publish-$($entry.Output)-$stamp.log")
        if ($LASTEXITCODE -ne 0) { throw "T10 $($entry.Project) publish failed." }
    }
    Write-Host "PASS Release and publish: artifacts/publish/t10 (evidence $stamp)"
} finally {
    Pop-Location
}
