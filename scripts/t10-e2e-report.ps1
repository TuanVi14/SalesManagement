function Get-T10E2eCases {
    [ordered]@{
        SaleDebt = @{ Group='Standard'; Tag='SALEDEBT'; Expected='120000 return, 120000 AR reduction, 0 cash' }
        SaleRefund = @{ Group='Standard'; Tag='SALEREFUND'; Expected='120000 return, 60000 AR reduction, 60000 cash out' }
        PurchaseDebt = @{ Group='Standard'; Tag='PURCHASEDEBT'; Expected='100000 return, 100000 AP reduction, 0 cash' }
        PurchaseRefund = @{ Group='Standard'; Tag='BUYREFUND'; Expected='100000 return, 50000 AP reduction, 50000 cash in' }
        HistoricalUnitsAndMultiReturn = @{ Group='Advanced'; Tag='HISTORY'; Expected='Historical unit and cost snapshots and two posted returns with 8 then 5 units remaining'; Handler='Invoke-T10AdvancedUnits' }
        ExcessQuantity = @{ Group='Advanced'; Tag='EXCESS'; Expected='Desktop and API reject 6 units with 5 remaining without posting'; Handler='Invoke-T10AdvancedUnits' }
        InsufficientStock = @{ Group='Advanced'; Tag='NOSTOCK'; Expected='Desktop keeps the same draft on insufficient stock and posts it after stock is restored'; Handler='Invoke-T10AdvancedBalance' }
        InsufficientCash = @{ Group='Advanced'; Tag='NOCASH'; Expected='Desktop keeps the same draft on insufficient cash and posts it after cash is restored'; Handler='Invoke-T10AdvancedBalance' }
        StaleVersion = @{ Group='Advanced'; Tag='STALE'; Expected='Independent Desktop sessions detect a stale saved draft'; Handler='Invoke-T10AdvancedStale' }
        PreviewChange = @{ Group='Advanced'; Tag='PREVIEWCHANGE'; Expected='Desktop detects changed return preview and requires new confirmation'; Handler='Invoke-T10AdvancedStale' }
        CashierAndWarehousePermissions = @{ Group='Security'; Tag='ROLEPOST'; Expected='Role-specific Desktop access and correct audit actors'; Handler='Invoke-T10SecurityRoles' }
        RefundPermissionAndAdminCompletion = @{ Group='Security'; Tag='ROLEREFUND'; Expected='Refund posting denied to limited roles and completed on the same draft by Admin'; Handler='Invoke-T10SecurityRoles' }
        CostRead = @{ Group='Security'; Tag='COSTREAD'; Expected='Cost fields omitted from unauthorized Desktop and HTTP reads'; Handler='Invoke-T10SecurityAccess' }
        DesktopSessionRevocation = @{ Group='Security'; Tag='REVOKE'; Expected='Revoked Desktop returns to LoginForm while the Admin session remains active'; Handler='Invoke-T10SecurityAccess' }
        GetTimeoutRecovery = @{ Group='Recovery'; Tag='GETTIMEOUT'; Expected='A timed-out GET recovers on the same document with identical SQL state'; Handler='Invoke-T10RecoveryFault' }
        PostResponseLossAfterCommitAndReplay = @{ Group='Recovery'; Tag='POSTLOSS'; Expected='A lost post response recovers on the same document and replay has no side effects'; Handler='Invoke-T10RecoveryFault' }
        ResizeKeyboardConfirmation = @{ Group='Recovery'; Tag='KEYBOARD'; Expected='Window resize, keyboard and default-No confirmation at physical DPI'; Handler='Invoke-T10RecoveryKeyboard' }
        Tooltip = @{ Group='Recovery'; Tag='TOOLTIP'; Expected='A long product name shows the verified tooltip at physical DPI'; Handler='Invoke-T10RecoveryTooltip' }
    }
}

function Write-T10E2eReport($Results,[string]$Folder,[string]$Database) {
    $Results.ToArray() | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $Folder 'summary.json')
    @('# T10-B Desktop E2E', '', "Fixture: $Database", '', '| ID | Method | Expected | Actual | Status | Artifact | Reason |',
        '|---|---|---|---|---|---|---|') + @($Results | ForEach-Object {
        '| ' + ((@($_.id,$_.method,$_.expected,$_.actual,$_.status,$_.artifact,$_.reason) |
            ForEach-Object { "$_" -replace '[\r\n|]', ' ' }) -join ' | ') + ' |'
    }) | Set-Content -LiteralPath (Join-Path $Folder 'summary.md')
    $remaining = @($Results | Where-Object status -eq 'NOT RUN' | ForEach-Object { "- $($_.id): $($_.reason)" })
    @('# Remaining acceptance', '', 'Follow scripts/T10-DESKTOP-QA.md for each remaining scenario.', '') + $remaining |
        Set-Content -LiteralPath (Join-Path $Folder 'owner-checklist.md')
}
