function New-T10QaRoleAccount($Context,[ValidateSet('Cashier','Warehouse')][string]$Role,
    [ValidatePattern('\A[A-Za-z0-9]+\z')][string]$Suffix) {
    if ($Context.ApiUrl -cnotmatch '\Ahttps://localhost:[0-9]{1,5}\z' -or
        $Context.Database -cnotmatch '\ASalesManagement_T04_T10_[0-9]{17}\z' -or
        $Context.CaseCode -cnotmatch '\AQA10-[A-Z0-9]{2,16}-[0-9]{14}\z') {
        throw 'Unexpected fixture, marker or URL for QA role account.'
    }
    $name = "$($Context.CaseCode)-$Suffix"
    $initial = 'QaInitial!' + [guid]::NewGuid().ToString('N')
    $updated = 'QaUpdated!' + [guid]::NewGuid().ToString('N')
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseProxy = $false
    $client = [Net.Http.HttpClient]::new($handler,$true)
    $client.Timeout = [TimeSpan]::FromSeconds(25)
    $client.MaxResponseContentBufferSize = 4MB
    $roleSession = [pscustomobject]@{
        Client=$client; ApiUrl=[uri]$Context.ApiUrl; AccessToken=$null; RefreshToken=$null
        AccessTokenExpiresAtUtc=$null; RefreshTokenExpiresAtUtc=$null; Profile=$null; HttpResults=$Context.Session.HttpResults
    }
    try {
        $account = Invoke-T10E2eApi $Context.Session POST 'api/v1/users' -ExpectedStatus 201 -Body @{
            username=$name; displayName=$name; roleCode=$Role; initialPassword=$initial; reason='T10 QA extended acceptance'
        }
        if ($account.id -le 0 -or $account.username -ine $name -or -not $account.isActive -or
            @($account.roleCodes).Count -ne 1 -or $account.roleCodes[0] -cne $Role) { throw 'Created QA account identity mismatch.' }
        $temporary = Invoke-T10E2eApi $roleSession POST 'api/v1/auth/login' -Body @{ username=$name; password=$initial }
        if (-not $temporary.mustChangePassword -or -not $temporary.accessToken) { throw 'Expected required password change.' }
        $roleSession.AccessToken = $temporary.accessToken
        $null = Invoke-T10E2eApi $roleSession POST 'api/v1/auth/change-password' -ExpectedStatus 204 -Body @{
            currentPassword=$initial; newPassword=$updated
        }
        $roleSession.AccessToken = $null
        $login = Invoke-T10E2eApi $roleSession POST 'api/v1/auth/login' -Body @{ username=$name; password=$updated }
        if ($login.mustChangePassword -or -not $login.accessToken -or -not $login.refreshToken) {
            throw 'QA role session is unavailable after changing the password.'
        }
        $roleSession.AccessToken = $login.accessToken
        $roleSession.RefreshToken = $login.refreshToken
        $roleSession.AccessTokenExpiresAtUtc = [datetimeoffset]$login.accessTokenExpiresAtUtc
        $roleSession.RefreshTokenExpiresAtUtc = [datetimeoffset]$login.refreshTokenExpiresAtUtc
        $profile = Invoke-T10E2eApi $roleSession GET 'api/v1/auth/me'
        if ($profile.username -ine $name -or @($profile.roleCodes).Count -ne 1 -or $profile.roleCodes[0] -cne $Role) {
            throw 'QA role profile did not match the created account.'
        }
        $required = if ($Role -eq 'Cashier') { 'SaleReturnPost' } else { 'PurchaseReturnPost' }
        $denied = if ($Role -eq 'Cashier') { 'PurchaseReturnPost','CashExpensePost' } else { 'SaleReturnPost','CashReceiptPost' }
        if ($required -cnotin $profile.permissionCodes -or 'CostRead' -cin $profile.permissionCodes -or
            @($denied | Where-Object { $_ -cin $profile.permissionCodes }).Count) { throw 'Unexpected QA role grants.' }
        $roleSession.Profile = $profile
        @{ Username=$name; Id=[long]$account.id; Role=$Role; Session=$roleSession
            Password=(ConvertTo-SecureString $updated -AsPlainText -Force) }
    } catch {
        $client.Dispose()
        throw
    }
}
