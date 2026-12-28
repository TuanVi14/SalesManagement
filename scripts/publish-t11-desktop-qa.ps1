#Requires -Version 7.4
[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) { throw 'Windows is required.' }

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$stamp = [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
$output = Join-Path $root "artifacts/publish/t11/$stamp"
$results = Join-Path $root 'artifacts/test-results'
if (Test-Path -LiteralPath $output) { throw 'This publish directory already exists.' }
$null = [IO.Directory]::CreateDirectory($output)
$null = [IO.Directory]::CreateDirectory($results)

Push-Location $root
try {
    $manifest = foreach ($entry in @(@{ Project = 'Api'; Directory = 'api' }, @{ Project = 'Desktop'; Directory = 'desktop' })) {
        $project = "SalesManagement.$($entry.Project)"
        $destination = Join-Path $output $entry.Directory
        & dotnet publish $project -c Release -r win-x64 --self-contained false -o $destination -m:1 -nr:false |
            Tee-Object -FilePath (Join-Path $results "t11-desktop-publish-$($entry.Directory)-$stamp.log") | Out-Host
        if ($LASTEXITCODE -ne 0) { throw "T11 $project publish failed." }

        foreach ($extension in @('exe', 'dll')) {
            $relativePath = "$($entry.Directory)/$project.$extension"
            $digest = Get-FileHash -LiteralPath (Join-Path $output $relativePath) -Algorithm SHA256
            [ordered]@{ path = $relativePath; sha256 = $digest.Hash }
        }
    }

    foreach ($entry in $manifest) {
        $digest = Get-FileHash -LiteralPath (Join-Path $output $entry.path) -Algorithm SHA256
        if ($digest.Hash -cne $entry.sha256) { throw "Publish hash mismatch for $($entry.path)." }
    }
    ConvertTo-Json -InputObject @($manifest) | Set-Content -LiteralPath (Join-Path $output 'sha256.json')
    Write-Host "PASS Windows x64 publish and SHA256: artifacts/publish/t11/$stamp"
}
finally {
    Pop-Location
}
