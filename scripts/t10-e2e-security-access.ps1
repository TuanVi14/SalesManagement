function Assert-T10NoCostResponse($Response,[string]$Stage) {
    if ($null -eq $Response) { throw "Empty HTTP response at $Stage." }
    $json = ConvertTo-Json -InputObject $Response -Depth 24 -Compress
    if ($json -match '"(?:costAmount|costUnitSnapshot|purchaseCostVariance|lastPurchasePrice)"\s*:') {
        throw "Unauthorized HTTP response exposes a cost property at $Stage."
    }
}

function Assert-T10RestrictedCostUi($Window,$Grid) {
    $elements = $Grid.FindAll([Windows.Automation.TreeScope]::Descendants,[Windows.Automation.Condition]::TrueCondition)
    foreach ($element in $elements) {
        if ($element.Current.ProcessId -eq $Window.Current.ProcessId -and -not $element.Current.IsOffscreen -and
            $element.Current.Name -match '^Giá vốn|^Chênh lệch') { throw 'Restricted Desktop exposes a cost field.' }
    }
    $variance = Find-T10Ui $Window 'ReturnVariance'
    if ($variance -and -not $variance.Current.IsOffscreen) { throw 'Restricted Desktop exposes purchase variance.' }
}

function Assert-T10AdminPostedCostUi($Editor,[bool]$Purchase) {
    $grid = Get-T10Ui $Editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
    $pattern = $grid.GetCurrentPattern([Windows.Automation.GridPattern]::Pattern)
    $null = Wait-T10Ui {
        for ($column = 0; $column -lt $pattern.Current.ColumnCount; $column++) {
            $cell = $pattern.GetItem(0,$column)
            if ($cell.Current.Name -like 'Giá vốn (đ) *' -and -not $cell.Current.IsOffscreen) {
                $cost = $cell.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
                if (($cost -replace '[^0-9]') -eq '90000') { return $true }
            }
        }
    } 'Admin posted cost 90000 VND'
    if ($Purchase) { Test-T10UiAmount $Editor 'ReturnVariance' 10000 }
}

function Invoke-T10CostReadRole($Context,[ValidateSet('Cashier','Warehouse')][string]$Role) {
    $purchase = $Role -eq 'Warehouse'
    $tag = if ($purchase) { 'COSTBUY' } else { 'COSTSALE' }
    $scenario = if ($purchase) { 'PurchaseDebt' } else { 'SaleDebt' }
    $code = $Context.CaseCode -replace '^QA10-[A-Z0-9]+-', "QA10-$tag-"
    $seed = New-T10E2eScenarioSeed -Session $Context.Session -Scenario $scenario -CaseCode $code
    $route = "api/v1/documents/returns/$($seed.Kind)"
    $origin = Invoke-T10E2eApi $Context.Session GET "$route/originals/$($seed.OriginId)"
    $preview = @{ originalDocumentId=$seed.OriginId; businessDate=$seed.BusinessDate; note=$code
        lines=@(@{ originalLineId=$origin.lines[0].id; quantity=2 }) }
    $account = New-T10QaRoleAccount $Context $Role $tag
    try {
        $session = $account.Session
        $restrictedPreview = Invoke-T10E2eApi $session POST "$route/preview" -Body $preview
        Assert-T10NoCostResponse $restrictedPreview "$Role preview"
        if ($restrictedPreview.total -ne $seed.ExpectedTotal -or @($restrictedPreview.lines).Count -ne 1) {
            throw "$Role received an unexpected return preview."
        }
        $result = Invoke-T10SecondaryDesktop $Context $account.Username $account.Password {
            param($pidUnderTest)
            $scope = Open-T10AdvancedReturnPage $pidUnderTest $seed.Kind
            $list = Get-T10Ui $scope.Page 'ReturnList' -Type ([Windows.Automation.ControlType]::DataGrid)
            Assert-T10RestrictedCostUi $scope.Page $list
            $editor = New-T10AdvancedReturnEditor $scope $seed.OriginNumber $code
            Set-T10AdvancedQuantity $editor $pidUnderTest 2
            Open-T10Ui $editor 'ReturnPreview'
            Test-T10UiAmount $editor 'ReturnTotal' $seed.ExpectedTotal
            $grid = Get-T10Ui $editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
            Assert-T10RestrictedCostUi $editor $grid
            Open-T10Ui $editor 'ReturnSave'
            $notice = Wait-T10AdvancedNotice $editor 'Đã lưu nháp #*'
            if ($notice -notmatch '#([0-9]+)') { throw 'Cannot identify the restricted draft.' }
            $documentId = [long]$Matches[1]
            $draftResponse = Invoke-T10E2eApi $session GET "$route/$documentId"
            Assert-T10NoCostResponse $draftResponse "$Role draft detail"
            if ($draftResponse.status -ne 0 -or $draftResponse.note -cne $code) { throw 'Unexpected draft identity.' }
            $grid = Get-T10Ui $editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
            Assert-T10RestrictedCostUi $editor $grid
            $draft = Save-T10AdvancedSnapshot $Context $seed "$tag-draft" -DraftId $documentId
            $expectedDraftCost = if ($purchase) { 0 } else { 90000 }
            if ($draft.docStatus -ne 0 -or [decimal]$draft.docCost -ne $expectedDraftCost) {
                throw 'Unexpected SQL draft status or cost.'
            }
            Save-T10VerifiedWindow $editor $pidUnderTest $Context.DesktopExe $Context.EvidenceFolder "$tag-draft"
            Open-T10Ui $editor 'ReturnPost'
            Invoke-T10AdvancedConfirmation $scope $editor $documentId $seed.ExpectedTotal $seed.ExpectedDebtReduction 0
            $null = Wait-T10AdvancedNotice $editor 'Đã ghi sổ phiếu*'
            $posted = Invoke-T10E2eApi $session GET "$route/$documentId"
            Assert-T10NoCostResponse $posted "$Role posted detail"
            $grid = Get-T10Ui $editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
            Assert-T10RestrictedCostUi $editor $grid
            Save-T10VerifiedWindow $editor $pidUnderTest $Context.DesktopExe $Context.EvidenceFolder "$tag-posted"
            Open-T10Ui $editor 'ReturnClose'
            $responseList = Invoke-T10E2eApi $session GET "$route`?search=$code"
            Assert-T10NoCostResponse $responseList "$Role posted list"
            if (@($responseList.items | Where-Object { $_.id -eq $documentId -and $_.status -eq 1 }).Count -ne 1 -or
                $posted.status -ne 1 -or $posted.originalDocumentId -ne $seed.OriginId) {
                throw "$Role could not find the verified posted document."
            }
            $editor = Open-T10AdvancedExistingReturn $scope $posted.number $code -Filter $posted.number
            $grid = Get-T10Ui $editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
            Assert-T10RestrictedCostUi $editor $grid
            Save-T10VerifiedWindow $editor $pidUnderTest $Context.DesktopExe $Context.EvidenceFolder "$tag-lookup"
            Open-T10Ui $editor 'ReturnClose'
            $null = Wait-T10UiReturnList $scope.Page
            $list = Get-T10Ui $scope.Page 'ReturnList' -Type ([Windows.Automation.ControlType]::DataGrid)
            Assert-T10RestrictedCostUi $scope.Page $list
            $sql = Save-T10AdvancedSnapshot $Context $seed "$tag-posted" -DraftId $documentId
            if ($sql.docStatus -ne 1 -or [long]$sql.docPostedBy -ne $account.Id -or [decimal]$sql.docCost -ne 90000) {
                throw "$Role posted document has unexpected SQL status, actor or cost."
            }
            @{ Id=$documentId; Number=$posted.number; Sql=$sql }
        }
        $adminPosted = Invoke-T10E2eApi $Context.Session GET "$route/$($result.Id)"
        if ($adminPosted.status -ne 1 -or $adminPosted.lines[0].costAmount -ne 90000 -or
            $null -eq $adminPosted.lines[0].costUnitSnapshot -or ($purchase -and $adminPosted.purchaseCostVariance -ne 10000)) {
            throw 'Admin HTTP response did not expose the expected posted cost.'
        }
        $scope = Open-T10AdvancedReturnPage $Context.ProcessId $seed.Kind
        $editor = Open-T10AdvancedExistingReturn $scope $result.Number $code -Filter $result.Number
        Assert-T10AdminPostedCostUi $editor $purchase
        Save-T10VerifiedWindow $editor $Context.ProcessId $Context.DesktopExe $Context.EvidenceFolder "$tag-admin"
        Open-T10Ui $editor 'ReturnClose'
        $after = Save-T10AdvancedSnapshot $Context $seed "$tag-lookup" -DraftId $result.Id
        Assert-T10AdvancedSnapshotEqual $result.Sql $after
        @{
            role=$Role; documentId=$result.Id; restrictedHttp='Preview, draft, posted list and detail omit cost'
            restrictedDesktop='List, draft, posted and lookup omit cost'
            adminPostedCost=90000; adminPurchaseVariance=$adminPosted.purchaseCostVariance
        } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Context.EvidenceFolder "$tag-access.json")
    } finally {
        $account.Session.Client.Dispose()
        $account.Password.Dispose()
    }
}

function Invoke-T10DesktopRevocation($Context) {
    $seed = New-T10E2eScenarioSeed -Session $Context.Session -Scenario PurchaseDebt -CaseCode $Context.CaseCode
    $account = New-T10QaRoleAccount $Context 'Warehouse' 'REVOKE'
    try {
        $route = 'api/v1/documents/returns/purchase'
        $readRoute = "$route/originals/$($seed.OriginId)"
        $session = $account.Session
        $beforeHttp = Invoke-T10E2eApi $session GET $readRoute
        if ($beforeHttp.document.id -ne $seed.OriginId) { throw 'QA session could not read the expected original.' }
        $sqlBefore = Save-T10AdvancedSnapshot $Context $seed 'before-revocation'
        Invoke-T10SecondaryDesktop $Context $account.Username $account.Password {
            param($pidUnderTest)
            $scope = Open-T10AdvancedReturnPage $pidUnderTest 'purchase'
            $beforeMain = Get-T10UiWindow $pidUnderTest 'ReturnsNavigation'
            Save-T10VerifiedWindow $beforeMain $pidUnderTest $Context.DesktopExe $Context.EvidenceFolder 'before-revocation'
            $userRoute = "api/v1/users/$($account.Id)"
            $user = Invoke-T10E2eApi $Context.Session GET $userRoute
            if ($user.id -ne $account.Id -or $user.username -ine $account.Username -or -not $user.isActive -or
                @($user.roleCodes).Count -ne 1 -or $user.roleCodes[0] -cne 'Warehouse') { throw 'Revocation target does not match the run account.' }
            $accessExpiry = ([datetimeoffset]$session.AccessTokenExpiresAtUtc).AddSeconds(-1)
            $refreshExpiry = [datetimeoffset]$session.RefreshTokenExpiresAtUtc
            if ([datetimeoffset]::UtcNow -ge $accessExpiry -or [datetimeoffset]::UtcNow -ge $refreshExpiry) {
                throw 'QA token expired before the revocation probe.'
            }
            $disabled = Invoke-T10E2eApi $Context.Session PATCH $userRoute -Body @{ isActive=$false; reason='T10-B Desktop revocation QA' }
            if ($disabled.id -ne $account.Id -or $disabled.username -ine $account.Username -or $disabled.isActive) {
                throw 'Expected QA account was not disabled.'
            }
            $null = Invoke-T10E2eApi $session GET $readRoute -ExpectedStatus 401
            $null = Invoke-T10E2eApi $session POST 'api/v1/auth/refresh' -ExpectedStatus 401 -Body @{ refreshToken=$session.RefreshToken }
            if ([datetimeoffset]::UtcNow -ge $accessExpiry -or [datetimeoffset]::UtcNow -ge $refreshExpiry) {
                throw 'A QA token expired during the revocation probes.'
            }
            $adminRead = Invoke-T10E2eApi $Context.Session GET $readRoute
            if ($adminRead.document.id -ne $seed.OriginId) { throw 'Admin session did not remain active.' }
            # Trigger a normal authenticated request on the actual Desktop and
            # record only control identity, since the login form contains protected input.
            if (@([T10E2e.Native]::Windows($pidUnderTest)) -contains $scope.MainHandle) {
                try {
                    $find = Find-T10Ui $scope.Page 'ReturnFind' -Enabled
                    if ($find) { Open-T10Ui $scope.Page 'ReturnFind' }
                } catch [Windows.Automation.ElementNotAvailableException] {
                    # A scheduled authenticated profile read may have closed the main window already.
                }
            }
            $login = Get-T10UiWindow $pidUnderTest 'SignInButton'
            $signIn = Get-T10Ui $login 'SignInButton'
            if ($signIn.Current.ProcessId -ne $pidUnderTest -or
                @([T10E2e.Native]::Windows($pidUnderTest)) -contains $scope.MainHandle) {
                throw 'Unexpected window after QA session revocation.'
            }
            Set-T10UiStep "Verified SignInButton after revocation on QA PID $pidUnderTest"
            @{
                pid=$pidUnderTest; loginWindow=$login.Current.Name; automationId=$signIn.Current.AutomationId
                accountId=$account.Id; originId=$seed.OriginId; disabled=$true; accessBefore=200; accessAfter=401
                refreshAfter=401; adminAfter=200; tokensUnexpiredAtProbe=$true
            } | ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Context.EvidenceFolder 'login-after-revocation.json')
        }
        $after = Save-T10AdvancedSnapshot $Context $seed 'after-revocation'
        Assert-T10AdvancedSnapshotEqual $sqlBefore $after
        return 'Published Warehouse Desktop returned to LoginForm; QA access and refresh returned 401 before expiry, Admin still read the source, and read-only SQL snapshots match.'
    } finally {
        $account.Session.Client.Dispose()
        $account.Password.Dispose()
    }
}

function Invoke-T10SecurityAccess {
    param([Parameter(Mandatory)]$Context)
    if ($Context.Case -eq 'DesktopSessionRevocation') { return Invoke-T10DesktopRevocation $Context }
    if ($Context.Case -ne 'CostRead') { throw 'Unsupported security access case.' }
    Invoke-T10CostReadRole $Context 'Cashier'
    Invoke-T10CostReadRole $Context 'Warehouse'
    return 'Cashier and Warehouse Desktop and HTTP views omit costs. Admin confirmed historical cost 90000 VND for both posted returns and purchase variance 10000 VND.'
}
