function Publish-T10BalanceFixtureDocument($Session,$Seed,[string]$Kind,[long]$ProductId,
    [long]$UnitId,[long]$PartnerId,[int]$Quantity,[decimal]$Price,[decimal]$Paid,[string]$Note) {
    $draft = Invoke-T10E2eApi $Session POST 'api/v1/documents' -ExpectedStatus 201 -Body @{
        docType=$Kind; businessDate=$Seed.BusinessDate; note=$Note; partnerId=$PartnerId
        paidAmount=$Paid; cashAccountId=$(if ($Paid -gt 0) { $Seed.CashAccountId } else { $null })
        lines=@(@{ productId=$ProductId; warehouseId=$Seed.WarehouseId; unitId=$UnitId; quantity=$Quantity; unitPrice=$Price })
    }
    if ($draft.id -le 0 -or $draft.status -ne 0 -or $draft.note -cne $Note -or -not $draft.rowVersion) {
        throw 'Unexpected balance setup draft.'
    }
    $posted = Invoke-T10E2eApi $Session POST "api/v1/documents/$($draft.id)/post" -Idempotent -Body @{
        expectedVersion=$draft.rowVersion
    }
    if ($posted.id -ne $draft.id -or $posted.status -ne 1 -or $posted.note -cne $Note -or
        $posted.paidAmount -ne $Paid -or $posted.total -ne ($Quantity * $Price)) {
        throw 'Balance setup document was not posted with the exact QA amounts.'
    }
}

function Assert-T10BalanceCounters($Before,$After,[string[]]$Increment) {
    $counterNames = @($Before.Keys) + @($After.Keys) + $Increment |
        Where-Object { $_ -like 'counter_*' } | Sort-Object -Unique
    foreach ($name in $counterNames) {
        $afterValue = [long]($After[$name] ?? 1)
        $beforeValue = [long]($Before[$name] ?? 1)
        if ($afterValue -ne ($beforeValue + [int]($name -in $Increment))) {
            throw "Unexpected numbering counter change: $name."
        }
    }
}

function Invoke-T10AdvancedBalance {
    param([Parameter(Mandatory)]$Context)

    if ($Context.Case -notin 'InsufficientStock','InsufficientCash') { throw 'Unknown balance acceptance case.' }
    $stock = $Context.Case -eq 'InsufficientStock'
    $standard = if ($stock) { 'PurchaseDebt' } else { 'SaleRefund' }
    $session = $Context.Session
    $caseCode = $Context.CaseCode
    $processId = $Context.ProcessId
    $capture = $Context.Capture
    $seed = New-T10E2eScenarioSeed -Session $session -Scenario $standard -CaseCode $caseCode
    $kind = $seed.Kind
    $route = "api/v1/documents/returns/$kind"
    $origin = Invoke-T10E2eApi $session GET "$route/originals/$($seed.OriginId)"
    $originLines = @($origin.lines)
    if ($origin.document.id -ne $seed.OriginId -or $originLines.Count -ne 1 -or
        $originLines[0].productId -ne $seed.ProductId -or $originLines[0].unitId -le 0) {
        throw 'Return origin does not identify the balance fixture item and unit.'
    }
    $unitId = $originLines[0].unitId
    $setupCode = "$caseCode-BAL"
    $counterparty = Invoke-T10E2eApi $session POST 'api/v1/partners' -ExpectedStatus 201 -Body @{
        code=$setupCode; fullName=$setupCode; isCustomer=$stock; isSupplier=(-not $stock); isActive=$true
    }
    if ($counterparty.id -le 0 -or $counterparty.code -cne $setupCode) { throw 'Unexpected balance fixture counterparty.' }

    if ($stock) {
        Publish-T10BalanceFixtureDocument $session $seed 'sale' $seed.ProductId $unitId $counterparty.id 19 60000 0 "$caseCode-DRAIN"
    } else {
        $cashProduct = Invoke-T10E2eApi $session POST 'api/v1/products' -ExpectedStatus 201 -Body @{
            code=$setupCode; name=$setupCode; baseUnitId=$unitId; defaultSalePrice=100000; minStockBase=0; isActive=$true; units=@()
        }
        if ($cashProduct.id -le 0 -or $cashProduct.code -cne $setupCode) { throw 'Unexpected balance fixture cash-only item.' }
        Publish-T10BalanceFixtureDocument $session $seed 'purchase' $cashProduct.id $unitId $counterparty.id 1 1180000 1180000 "$caseCode-DRAIN"
    }
    $before = Save-T10AdvancedSnapshot $Context $seed 'before'
    $expectedStock = if ($stock) { 1 } else { 16 }
    $expectedCash = if ($stock) { 1000000 } else { 0 }
    if ([decimal]$before.stockQty -ne $expectedStock -or [decimal]$before.cash -ne $expectedCash -or
        [decimal]$before.debt -ne $seed.ExpectedOriginalOutstanding -or [long]$before.returnCount -ne 0) {
        throw 'Setup did not create the isolated stock or cash shortage.'
    }

    $scope = Open-T10AdvancedReturnPage $processId $kind
    $editor = New-T10AdvancedReturnEditor $scope $seed.OriginNumber $caseCode
    Set-T10AdvancedQuantity $editor $processId $seed.Quantity
    Open-T10Ui $editor 'ReturnPreview'
    Test-T10UiAmount $editor 'ReturnTotal' $seed.ExpectedTotal
    Test-T10UiAmount $editor 'ReturnOutstanding' $seed.ExpectedOriginalOutstanding
    Test-T10UiAmount $editor 'ReturnDebtReduction' $seed.ExpectedDebtReduction
    Test-T10UiAmount $editor 'ReturnRefund' $seed.ExpectedRefund
    Open-T10Ui $editor 'ReturnSave'
    $saved = Wait-T10AdvancedNotice $editor 'Đã lưu nháp #*'
    if ($saved -notmatch '^Đã lưu nháp #([0-9]+)\.$') { throw 'Saved balance test draft has no exact ID.' }
    $draftId = [long]$Matches[1]
    Open-T10Ui $editor 'ReturnClose'
    $draftLabel = "Nháp #$draftId"
    $editor = Open-T10AdvancedExistingReturn $scope $draftLabel $caseCode
    $draft = Save-T10AdvancedSnapshot $Context $seed 'draft' -DraftId $draftId
    if ([int]$draft.docStatus -ne 0 -or [long]$draft.returnCount -ne 1 -or
        [decimal]$draft.docTotal -ne $seed.ExpectedTotal -or [decimal]$draft.docQty -ne $seed.Quantity) {
        throw 'The exact reviewed draft was not saved.'
    }
    foreach ($metric in 'stockQty','stockValue','stockLedgerQty','stockLedgerValue','stockCount','debt','debtLedger','debtCount','cash','cashLedger','cashCount','returnPostKeys') {
        if ($before[$metric] -cne $draft[$metric]) { throw "Saving draft changed $metric." }
    }
    Assert-T10BalanceCounters $before $draft @()

    if (-not $stock) { Select-T10UiCombo $editor 'ReturnCash' $seed.CashAccountName }
    Open-T10Ui $editor 'ReturnPost'
    Invoke-T10AdvancedConfirmation $scope $editor $draftId $seed.ExpectedTotal $seed.ExpectedDebtReduction $seed.ExpectedRefund
    $blockedNotice = if ($stock) { 'Tồn kho không đủ để trả hàng mua. Kiểm tra kho trước khi ghi sổ.' } else {
        'Quỹ không đủ số dư để hoàn tiền. Chứng từ vẫn là nháp.'
    }
    $null = Wait-T10AdvancedNotice $editor $blockedNotice
    $blocked = Save-T10AdvancedSnapshot $Context $seed 'blocked' -DraftId $draftId
    Assert-T10AdvancedSnapshotEqual $draft $blocked
    Set-T10UiStep "Verified blocked draft #$draftId and unchanged ledger, projection, counter and idempotency metrics"
    $null = & $capture 'draft' $kind
    Open-T10Ui $editor 'ReturnClose'

    if ($stock) {
        Publish-T10BalanceFixtureDocument $session $seed 'purchase' $seed.ProductId $unitId $seed.PartnerId 1 45000 0 "$caseCode-RESTORE"
    } else {
        Publish-T10BalanceFixtureDocument $session $seed 'sale' $cashProduct.id $unitId $seed.PartnerId 1 100000 100000 "$caseCode-RESTORE"
    }
    $restored = Save-T10AdvancedSnapshot $Context $seed 'restored' -DraftId $draftId
    $expectedRestoredStock = if ($stock) { 2 } else { 16 }
    $expectedRestoredCash = if ($stock) { 1000000 } else { 100000 }
    if ($restored.docVersion -cne $blocked.docVersion -or [int]$restored.docStatus -ne 0 -or
        [long]$restored.returnCount -ne 1 -or [decimal]$restored.stockQty -ne $expectedRestoredStock -or
        [decimal]$restored.cash -ne $expectedRestoredCash -or $restored.returnPostKeys -cne $blocked.returnPostKeys) {
        throw 'Restoring balance unexpectedly changed the blocked draft or failed to restore the balances.'
    }

    $editor = Open-T10AdvancedExistingReturn $scope $draftLabel $caseCode
    if (-not $stock) { Select-T10UiCombo $editor 'ReturnCash' $seed.CashAccountName }
    Open-T10Ui $editor 'ReturnPost'
    Invoke-T10AdvancedConfirmation $scope $editor $draftId $seed.ExpectedTotal $seed.ExpectedDebtReduction $seed.ExpectedRefund
    $null = Wait-T10AdvancedNotice $editor 'Đã ghi sổ phiếu *.'
    $posted = Save-T10AdvancedSnapshot $Context $seed 'posted' -DraftId $draftId
    $stockDelta = if ($stock) { -2 } else { 2 }
    $valueDelta = if ($stock) { -90000 } else { 90000 }
    $paymentDelta = if ($stock) { 0 } else { 1 }
    if ([int]$posted.docStatus -ne 1 -or $posted.docVersion -ceq $restored.docVersion -or $posted.docNumber -eq 'NONE' -or
        [long]$posted.docPostedBy -le 0 -or [decimal]$posted.docTotal -ne $seed.ExpectedTotal -or [decimal]$posted.docQty -ne $seed.Quantity -or
        [decimal]$posted.docCost -ne 90000 -or [long]$posted.returnCount -ne 1 -or [long]$posted.postedReturnCount -ne 1 -or
        [decimal]$posted.stockQty -ne ([decimal]$restored.stockQty + $stockDelta) -or
        [decimal]$posted.stockValue -ne ([decimal]$restored.stockValue + $valueDelta) -or
        [decimal]$posted.stockLedgerQty -ne [decimal]$posted.stockQty -or [decimal]$posted.stockLedgerValue -ne [decimal]$posted.stockValue -or
        [long]$posted.stockCount -ne ([long]$restored.stockCount + 1) -or
        [decimal]$posted.debt -ne ([decimal]$restored.debt - $seed.ExpectedDebtReduction) -or [decimal]$posted.debtLedger -ne [decimal]$posted.debt -or
        [long]$posted.debtCount -ne ([long]$restored.debtCount + 1) -or
        [decimal]$posted.cash -ne ([decimal]$restored.cash - $seed.ExpectedRefund) -or [decimal]$posted.cashLedger -ne [decimal]$posted.cash -or
        [long]$posted.cashCount -ne ([long]$restored.cashCount + $paymentDelta) -or
        [long]$posted.paymentCount -ne $paymentDelta -or [decimal]$posted.docCash -ne $seed.ExpectedRefund -or
        [long]$posted.docAuditCount -ne ([long]$restored.docAuditCount + 1) -or
        [long]$posted.returnPostKeys -ne ([long]$restored.returnPostKeys + 1) -or [long]$posted.docPostKeys -ne 1) {
        throw 'The restored draft did not post exactly once with the expected ledger and settlement changes.'
    }
    $year = $seed.BusinessDate.Substring(0,4)
    $increments = if ($stock) { @("counter_4_$year") } else { @("counter_3_$year","counter_6_$year") }
    Assert-T10BalanceCounters $restored $posted $increments
    $null = & $capture 'posted' $kind
    Open-T10Ui $editor 'ReturnClose'
    $editor = Open-T10AdvancedExistingReturn $scope $posted.docNumber $caseCode $posted.docNumber
    if ((Get-T10Ui $editor 'ReturnSave').Current.IsEnabled -or (Get-T10Ui $editor 'ReturnPost').Current.IsEnabled) {
        throw 'The posted return is editable.'
    }
    $lookup = Save-T10AdvancedSnapshot $Context $seed 'lookup' -DraftId $draftId
    Assert-T10AdvancedSnapshotEqual $posted $lookup
    $null = & $capture 'lookup' $kind
    Open-T10Ui $editor 'ReturnClose'

    "Desktop blocked draft #$draftId with unchanged SQL metrics. After restoration and fresh confirmation, the same draft posted once as $($posted.docNumber) and reopened read-only."
}
