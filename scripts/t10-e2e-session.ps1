function Invoke-T10SecondaryDesktop($Context,[string]$Username,[SecureString]$Password,[scriptblock]$Action) {
    if ($Context.ApiUrl -cnotmatch '\Ahttps://localhost:[0-9]{1,5}\z' -or
        $Context.Database -cnotmatch '\ASalesManagement_T04_T10_[0-9]{17}\z' -or
        (Resolve-Path (Join-Path $Context.Root 'artifacts/publish/t10/desktop/SalesManagement.Desktop.exe')).Path -ine $Context.DesktopExe) {
        throw 'Invalid QA identity for the additional Desktop.'
    }
    $state = @{}
    $stateNames = 't10UiPid','t10UiExecutable','t10UiEvidenceFolder','t10UiAuthenticated','t10UiActions','t10UiStep','t10UiWait'
    foreach ($name in $stateNames) { $state[$name] = Get-Variable -Scope Script -Name $name -ValueOnly -ErrorAction SilentlyContinue }
    $desktop = Start-Process -FilePath $Context.DesktopExe -WorkingDirectory (Split-Path $Context.DesktopExe) -PassThru `
        -Environment @{ SALESMANAGEMENT_API_URL = [string]$Context.ApiUrl }
    try {
        if ($desktop.Path -ine $Context.DesktopExe) { throw 'Unexpected secondary Desktop executable.' }
        @{ pid=$desktop.Id; executable=$desktop.Path; database=$Context.Database; apiUrl=$Context.ApiUrl
            startedAt=$desktop.StartTime.ToUniversalTime(); username=$Username } |
            ConvertTo-Json | Add-Content -LiteralPath (Join-Path $Context.EvidenceFolder 'secondary-desktop.log')
        Connect-T10DesktopUi $desktop.Id $Context.ApiUrl $Username $Password $Context.DesktopExe $Context.EvidenceFolder
        & $Action $desktop.Id
    } catch {
        Save-T10UiFailure
        throw
    } finally {
        try {
            if (-not $desktop.HasExited) {
                $null = $desktop.CloseMainWindow()
                if (-not $desktop.WaitForExit(2500)) {
                    $desktop.Kill()
                    $null = $desktop.WaitForExit(5000)
                }
            }
        } finally {
            $desktop.Dispose()
            foreach ($name in $stateNames) { Set-Variable -Scope Script -Name $name -Value $state[$name] }
        }
    }
}
