function Confirm-T10QaRoleReturnScope($Scope,$Session) {
    $opposite = if ($Scope.Kind -eq 'sale') {
        @{ Kind='purchase'; Id='PurchaseReturnTab'; Caption='Trả hàng mua' }
    } else {
        @{ Kind='sale'; Id='SaleReturnTab'; Caption='Trả hàng bán' }
    }
    $main = Get-T10UiWindow $Scope.ProcessId 'ReturnsNavigation'
    $tabs = Get-T10Ui $main 'ReturnKinds' -Type ([Windows.Automation.ControlType]::Tab)
    $tabType = [Windows.Automation.ControlType]::TabItem
    if ((Find-T10Ui $tabs $opposite.Id -Type $tabType) -or (Find-T10Ui $tabs -Name $opposite.Caption -Type $tabType)) {
        throw 'The restricted Desktop exposes the opposite return tab.'
    }
    $null = Invoke-T10E2eApi $Session GET "api/v1/documents/returns/$($Scope.Kind)"
    $null = Invoke-T10E2eApi $Session GET "api/v1/documents/returns/$($opposite.Kind)" -ExpectedStatus 403
    Set-T10UiStep "Verified $($Scope.Kind) tab and HTTP access with $($opposite.Kind) denied"
}

function Get-T10QaRoleDraftId($Editor,[int]$ProcessId) {
    Wait-T10Ui {
        $type = [Windows.Automation.PropertyCondition]::new(
            [Windows.Automation.AutomationElement]::ControlTypeProperty,[Windows.Automation.ControlType]::Text)
        $texts = $Editor.FindAll([Windows.Automation.TreeScope]::Descendants,$type)
        foreach ($candidate in $texts) {
            $text = $candidate.Current
            if ($text.ProcessId -eq $ProcessId -and -not $text.IsOffscreen -and $text.Name -match '^Phiếu #([1-9][0-9]*) · Nháp$') {
                return [long]$Matches[1]
            }
        }
    } 'exact saved draft heading'
}

function Assert-T10QaRolePosting($Context,$Seed,[long]$DraftId,[long]$ActorId,$Draft,$Posted) {
    $cashDelta = if ($Seed.Kind -eq 'sale') { -$Seed.ExpectedRefund } else { $Seed.ExpectedRefund }
    $stockDelta = if ($Seed.Kind -eq 'sale') { $Seed.Quantity } else { -$Seed.Quantity }
    $paymentCount = [int]($Seed.ExpectedRefund -gt 0)
    if ([long]$Posted.doc -ne $DraftId -or [int]$Posted.docStatus -ne 1 -or
        $Posted.docVersion -ceq $Draft.docVersion -or $Posted.docNumber -eq 'NONE' -or
        [long]$Posted.docPostedBy -ne $ActorId -or [long]$Posted.returnCount -ne 1 -or
        [long]$Posted.postedReturnCount -ne 1 -or [decimal]$Posted.docTotal -ne $Seed.ExpectedTotal -or
        [decimal]$Posted.docQty -ne $Seed.Quantity -or [decimal]$Posted.docCash -ne $Seed.ExpectedRefund -or
        [long]$Posted.paymentCount -ne $paymentCount -or [long]$Posted.docPostKeys -ne 1 -or
        [long]$Posted.returnPostKeys -ne ([long]$Draft.returnPostKeys + 1) -or
        [long]$Posted.docAuditCount -ne ([long]$Draft.docAuditCount + 1) -or
        [decimal]$Posted.stockQty -ne ([decimal]$Draft.stockQty + $stockDelta) -or
        [decimal]$Posted.stockLedgerQty -ne [decimal]$Posted.stockQty -or
        [long]$Posted.stockCount -ne ([long]$Draft.stockCount + 1) -or
        [decimal]$Posted.debt -ne ([decimal]$Draft.debt - $Seed.ExpectedDebtReduction) -or
        [decimal]$Posted.debtLedger -ne [decimal]$Posted.debt -or
        [long]$Posted.debtCount -ne ([long]$Draft.debtCount + 1) -or
        [decimal]$Posted.cash -ne ([decimal]$Draft.cash + $cashDelta) -or
        [decimal]$Posted.cashLedger -ne [decimal]$Posted.cash -or
        [long]$Posted.cashCount -ne ([long]$Draft.cashCount + $paymentCount)) {
        throw "Return #$DraftId did not post exactly once with actor $ActorId and the expected settlements."
    }

    $action = if ($Seed.Kind -eq 'sale') { 'SaleReturnPosted' } else { 'PurchaseReturnPosted' }
    $admin = $Context.Session
    $audit = Invoke-T10E2eApi $admin GET 'api/v1/admin/audit?page=1&pageSize=200'
    $postEvents = @($audit.items | Where-Object { $_.action -ceq $action -and $_.entityType -ceq 'Document' -and $_.entityId -eq $DraftId })
    if ($postEvents.Count -ne 1 -or $postEvents[0].userId -ne $ActorId) {
        throw "Posting audit does not identify the expected actor for return #$DraftId."
    }
    $postEvents[0] | Select-Object id,userId,action,entityType,entityId,occurredAtUtc |
        ConvertTo-Json | Set-Content -LiteralPath (Join-Path $Context.EvidenceFolder "audit-$($Seed.Kind)-posting.json")
}

function Complete-T10QaRoleReturn($Context,$Scope,$Editor,$Seed,[long]$DraftId,[long]$ActorId,$Draft) {
    $kind = $Seed.Kind
    if ($Seed.ExpectedRefund -gt 0) { Select-T10UiCombo $Editor 'ReturnCash' $Seed.CashAccountName }
    Open-T10Ui $Editor 'ReturnPost'
    Invoke-T10AdvancedConfirmation $Scope $Editor $DraftId $Seed.ExpectedTotal $Seed.ExpectedDebtReduction $Seed.ExpectedRefund
    $null = Wait-T10AdvancedNotice $Editor 'Đã ghi sổ phiếu *.'
    $posted = Save-T10AdvancedSnapshot $Context $Seed "$kind-posted" -DraftId $DraftId
    Assert-T10QaRolePosting $Context $Seed $DraftId $ActorId $Draft $posted
    $null = Save-T10VerifiedWindow $Editor $Scope.ProcessId $Context.DesktopExe $Context.EvidenceFolder "$kind-posted"
    Open-T10Ui $Editor 'ReturnClose'

    $lookup = Open-T10AdvancedExistingReturn $Scope $posted.docNumber $Seed.CaseCode $posted.docNumber
    if ((Get-T10Ui $lookup 'ReturnSave').Current.IsEnabled -or (Get-T10Ui $lookup 'ReturnPost').Current.IsEnabled) {
        throw 'Posted role-test return is editable.'
    }
    $readback = Save-T10AdvancedSnapshot $Context $Seed "$kind-lookup" -DraftId $DraftId
    Assert-T10AdvancedSnapshotEqual $posted $readback
    $null = Save-T10VerifiedWindow $lookup $Scope.ProcessId $Context.DesktopExe $Context.EvidenceFolder "$kind-lookup"
    Open-T10Ui $lookup 'ReturnClose'
    $posted.docNumber
}

function Invoke-T10SecurityRoles {
    param([Parameter(Mandatory)]$Context)

    if ($Context.Case -notin 'CashierAndWarehousePermissions','RefundPermissionAndAdminCompletion' -or
        $Context.CaseCode -cnotmatch '^QA10-[A-Z0-9]{2,16}-([0-9]{14})$') {
        throw 'Invalid QA role acceptance case.'
    }
    $stamp = $Matches[1]
    $refund = $Context.Case -eq 'RefundPermissionAndAdminCompletion'
    $admin = $Context.Session
    $adminId = 0
    if ($refund) {
        $profile = Invoke-T10E2eApi $admin GET 'api/v1/auth/me'
        $directory = Invoke-T10E2eApi $admin GET 'api/v1/users?page=1&pageSize=200'
        $admins = @($directory.items | Where-Object { $_.username -ieq $profile.username -and $_.isActive -and $_.roleCodes -contains 'Admin' })
        if ($admins.Count -ne 1 -or $admins[0].id -le 0 -or $profile.roleCodes -notcontains 'Admin') {
            throw 'Cannot bind the verified fixture Admin to an audit actor.'
        }
        $adminId = [long]$admins[0].id
    }

    $outcomes = foreach ($role in 'Cashier','Warehouse') {
        $kind = if ($role -eq 'Cashier') { 'sale' } else { 'purchase' }
        $suffix = if ($refund) { 'Refund' } else { 'Debt' }
        $scenario = if ($kind -eq 'sale') { "Sale$suffix" } else { "Purchase$suffix" }
        $prefix = if ($refund) { 'RFND' } else { 'ROLE' }
        $code = "QA10-$prefix$($kind.ToUpperInvariant())-$stamp"
        $seed = New-T10E2eScenarioSeed -Session $admin -Scenario $scenario -CaseCode $code
        $before = Save-T10AdvancedSnapshot $Context $seed "$kind-before"
        $route = "api/v1/documents/returns/$kind"
        $account = New-T10QaRoleAccount $Context $role "$prefix$role"
        try {
            $worker = $account.Session
            $workerId = [long]$account.Id
            $postedOrDraftId = Invoke-T10SecondaryDesktop $Context $account.Username $account.Password {
                param($workerPid)

                $scope = Open-T10AdvancedReturnPage $workerPid $kind
                Confirm-T10QaRoleReturnScope $scope $worker
                $editor = New-T10AdvancedReturnEditor $scope $seed.OriginNumber $seed.CaseCode
                Set-T10AdvancedQuantity $editor $workerPid $seed.Quantity
                Open-T10Ui $editor 'ReturnPreview'
                Test-T10UiAmount $editor 'ReturnTotal' $seed.ExpectedTotal
                Test-T10UiAmount $editor 'ReturnOutstanding' $seed.ExpectedOriginalOutstanding
                Test-T10UiAmount $editor 'ReturnDebtReduction' $seed.ExpectedDebtReduction
                Test-T10UiAmount $editor 'ReturnRefund' $seed.ExpectedRefund
                Open-T10Ui $editor 'ReturnSave'
                $draftId = Get-T10QaRoleDraftId $editor $workerPid
                $draftDto = Invoke-T10E2eApi $worker GET "$route/$draftId"
                if ($draftDto.id -ne $draftId -or $draftDto.originalDocumentId -ne $seed.OriginId -or
                    $draftDto.note -cne $seed.CaseCode -or $draftDto.status -ne 0 -or $draftDto.total -ne $seed.ExpectedTotal -or
                    [Convert]::FromBase64String([string]$draftDto.rowVersion).Length -ne 8) {
                    throw 'Restricted Desktop did not save the intended QA draft.'
                }
                $draft = Save-T10AdvancedSnapshot $Context $seed "$kind-draft" -DraftId $draftId
                if ([long]$draft.returnCount -ne 1 -or [long]$draft.postedReturnCount -ne 0 -or [int]$draft.docStatus -ne 0) {
                    throw 'Initial role test draft is not unique and unposted.'
                }
                foreach ($metric in $before.Keys) {
                    if ($metric -match '^(sourceVersion|stock|debt|cash|counter_|returnPostKeys)' -and $draft[$metric] -cne $before[$metric]) {
                        throw "Saving the role test draft corrupted $metric."
                    }
                }
                if (-not $refund) {
                    return Complete-T10QaRoleReturn $Context $scope $editor $seed $draftId $workerId $draft
                }
                $cashVerb = if ($kind -eq 'sale') { 'chi tiền' } else { 'thu tiền' }
                $null = Wait-T10AdvancedNotice $editor "Cần người có quyền $cashVerb để ghi sổ phiếu có tiền hoàn. Có thể lưu nháp."
                if ((Get-T10Ui $editor 'ReturnPost').Current.IsEnabled -or (Get-T10Ui $editor 'ReturnCash').Current.IsEnabled) {
                    throw 'Restricted Desktop allows confirmation of a cash refund.'
                }
                $denial = Invoke-T10E2eApi $worker POST "$route/$draftId/post" -ExpectedStatus 403 -Idempotent -Body @{
                    expectedVersion=$draftDto.rowVersion; cashAccountId=$seed.CashAccountId; confirmedRefundAmount=$seed.ExpectedRefund
                }
                if ($denial.code -cne 'return_refund_forbidden') { throw 'API did not identify denied cash refund permission.' }
                $blocked = Save-T10AdvancedSnapshot $Context $seed "$kind-blocked" -DraftId $draftId
                Assert-T10AdvancedSnapshotEqual $draft $blocked
                $null = Save-T10VerifiedWindow $editor $workerPid $Context.DesktopExe $Context.EvidenceFolder "$kind-blocked"
                Open-T10Ui $editor 'ReturnClose'
                $draftId
            }
            if (-not $refund) {
                "$role posted $postedOrDraftId as QA actor $workerId"
                continue
            }

            $draftId = [long]$postedOrDraftId
            if ($draftId -le 0) { throw 'Missing draft ID for the Admin handoff.' }
            $scope = Open-T10AdvancedReturnPage $Context.ProcessId $kind
            $editor = Open-T10AdvancedExistingReturn $scope "Nháp #$draftId" $seed.CaseCode
            $handoff = Save-T10AdvancedSnapshot $Context $seed "$kind-admin-handoff" -DraftId $draftId
            $blockedPath = Join-Path $Context.EvidenceFolder "sql-$kind-blocked.json"
            $blocked = (Get-Content -LiteralPath $blockedPath -Raw | ConvertFrom-Json -AsHashtable).metrics
            Assert-T10AdvancedSnapshotEqual $blocked $handoff
            $number = Complete-T10QaRoleReturn $Context $scope $editor $seed $draftId $adminId $handoff
            "$role saved and was denied on #$draftId; Admin posted that draft as $number"
        } finally {
            $account.Session.Client.Dispose()
            $account.Password.Dispose()
        }
    }
    $outcomes -join '; '
}
