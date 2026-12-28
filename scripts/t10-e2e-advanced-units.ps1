function New-T10AdvancedUnitSeed($Context,[switch]$Historical) {
    $session = $Context.Session
    $code = $Context.CaseCode
    $date = [datetime]::UtcNow.AddHours(7).ToString('yyyy-MM-dd',[Globalization.CultureInfo]::InvariantCulture)
    $units = @( (Invoke-T10E2eApi $session GET 'api/v1/units?search=CHAI&isActive=true').items | Where-Object code -CEQ 'CHAI' )
    if ($units.Count -ne 1) { throw 'Missing exact CHAI unit.' }
    $base = $units[0]
    $unit = $base
    $factor = 1
    $quantity = 10
    $price = 60000
    $conversions = @()
    if ($Historical) {
        $unit = Invoke-T10E2eApi $session POST 'api/v1/units' -ExpectedStatus 201 -Body @{ code="U-$code"; name="Thùng $code"; isActive=$true }
        $factor = 10
        $quantity = 1
        $price = 600000
        $conversions = @(@{ unitId=$unit.id; factorToBase=10; isActive=$true })
    }
    $warehouse = Invoke-T10E2eApi $session POST 'api/v1/warehouses' -ExpectedStatus 201 -Body @{ code=$code; name=$code; isActive=$true }
    $partner = Invoke-T10E2eApi $session POST 'api/v1/partners' -ExpectedStatus 201 -Body @{ code=$code; fullName=$code; isCustomer=$true; isActive=$true }
    $cash = Invoke-T10E2eApi $session POST 'api/v1/cash-accounts' -ExpectedStatus 201 -Body @{ code=$code; name=$code; method=1; isActive=$true }
    $productName = "Tên hàng gốc $code"
    $product = Invoke-T10E2eApi $session POST 'api/v1/products' -ExpectedStatus 201 -Body @{
        code=$code; name=$productName; baseUnitId=$base.id; defaultSalePrice=$price; minStockBase=0; isActive=$true; units=$conversions
    }
    $opening = Invoke-T10E2eApi $session POST 'api/v1/opening-batches' -ExpectedStatus 201 -Body @{
        businessDate=$date; note=$code; lines=@(
            @{ kind=1; productId=$product.id; warehouseId=$warehouse.id; unitId=$base.id; quantityEntered=20; valueVnd=900000 }
            @{ kind=4; cashAccountId=$cash.id; valueVnd=1000000 }
        )
    }
    if ($opening.totals.validCount -ne 2) { throw 'Opening stock and cash did not validate.' }
    $batch = Invoke-T10E2eApi $session POST "api/v1/opening-batches/$($opening.batch.id)/post" -Idempotent -Body @{ expectedVersion=$opening.batch.rowVersion }
    if ($batch.status -ne 1) { throw 'Opening batch is not Posted.' }
    $draft = Invoke-T10E2eApi $session POST 'api/v1/documents' -ExpectedStatus 201 -Body @{
        docType='sale'; businessDate=$date; note=$code; partnerId=$partner.id; paidAmount=0
        lines=@(@{ productId=$product.id; warehouseId=$warehouse.id; unitId=$unit.id; quantity=$quantity; unitPrice=$price })
    }
    $origin = Invoke-T10E2eApi $session POST "api/v1/documents/$($draft.id)/post" -Idempotent -Body @{ expectedVersion=$draft.rowVersion }
    if ($origin.id -ne $draft.id -or $origin.status -ne 1 -or $origin.total -ne 600000 -or $origin.lines[0].quantityBase -ne 10) {
        throw 'The origin must contain exactly ten base units and 600000 VND.'
    }
    if ($Historical) {
        $current = Invoke-T10E2eApi $session GET "api/v1/products/$($product.id)"
        $updated = Invoke-T10E2eApi $session PATCH "api/v1/products/$($product.id)" -Body @{
            code=$code; name="Tên hàng mới $code"; baseUnitId=$base.id; defaultSalePrice=99000
            minStockBase=0; isActive=$true; rowVersion=$current.rowVersion
            units=@(@{ unitId=$unit.id; factorToBase=10; isActive=$false })
        }
        $disabled = @($updated.units | Where-Object { $_.unitId -eq $unit.id -and -not $_.isActive })
        if ($updated.name -ceq $productName -or $updated.defaultSalePrice -ne 99000 -or $disabled.Count -ne 1) {
            throw 'Current product name, price and unit state did not change as required.'
        }
    }
    @{
        OriginId=[long]$origin.id; OriginNumber=$origin.number; LineId=[long]$origin.lines[0].id
        ProductId=$product.id; WarehouseId=$warehouse.id; CashAccountId=$cash.id
        BusinessDate=$date; ProductName=$productName; UnitName=$unit.name; UnitId=$unit.id; Factor=$factor
    }
}

function Assert-T10AdvancedHistoricalGrid($Editor,$Seed,[Nullable[decimal]]$Remaining) {
    $grid = Get-T10Ui $Editor 'ReturnLines' -Type ([Windows.Automation.ControlType]::DataGrid)
    $pattern = $grid.GetCurrentPattern([Windows.Automation.GridPattern]::Pattern)
    $expected = @{
        'Hàng theo hóa đơn gốc' = $Seed.ProductName
        'Đơn vị gốc' = $Seed.UnitName
        'Hệ số' = [string]$Seed.Factor
    }
    if ($null -ne $Remaining) { $expected['Còn trả (cơ sở)'] = [string]$Remaining }
    foreach ($label in $expected.Keys) {
        $null = Wait-T10Ui {
            for ($column = 0; $column -lt $pattern.Current.ColumnCount; $column++) {
                $cell = $pattern.GetItem(0,$column)
                if ($cell.Current.Name -notlike "$label *") { continue }
                $value = $cell.GetCurrentPattern([Windows.Automation.ValuePattern]::Pattern).Current.Value
                if ($label -eq 'Hàng theo hóa đơn gốc' -and $value.EndsWith(" · $($expected[$label])",[StringComparison]::Ordinal)) { return $true }
                if ($value -ceq $expected[$label]) { return $true }
            }
        } "historical UI cell $label with expected value $($expected[$label])"
    }
    Set-T10UiStep "Verified historical grid name, unit, factor $($Seed.Factor), remaining $Remaining"
}

function Close-T10AdvancedExcessEditor($Scope,$Editor) {
    $editorRoot = [T10E2e.Native]::GetAncestor([IntPtr]$Editor.Current.NativeWindowHandle,2)
    Open-T10Ui $Editor 'ReturnClose'
    $confirm = Wait-T10Ui {
        $windows = @([T10E2e.Native]::Windows($Scope.ProcessId))
        if ($windows -notcontains $editorRoot) { return @{ Closed=$true } }
        foreach ($handle in $windows) {
            if ($handle -eq $editorRoot -or [T10E2e.Native]::WindowTitle($handle) -cne $Scope.Caption -or
                -not (Test-T10UiOwner $handle $editorRoot)) { continue }
            $window = [Windows.Automation.AutomationElement]::FromHandle($handle)
            if ($window.Current.ProcessId -ne $Scope.ProcessId -or $window.Current.ClassName -cne '#32770') { continue }
            $message = Find-T10Ui $window '65535'
            $button = Find-T10Ui $window '6' -Enabled
            if ($message.Current.Name -ceq 'Bỏ các thay đổi chưa lưu và đóng phiếu?' -and $button.Current.ClassName -ceq 'Button') {
                return @{ Handle=$handle; Button=[IntPtr]$button.Current.NativeWindowHandle }
            }
        }
    } 'closed editor or owned discard-unsaved confirmation'
    if (-not $confirm.Closed) {
        if ([T10E2e.Native]::GetDlgCtrlID($confirm.Button) -ne 6 -or
            -not [T10E2e.Native]::QueueButtonClick($confirm.Button,$confirm.Handle,$Scope.ProcessId)) {
            throw 'Unable to close unsaved return through its verified confirmation.'
        }
        $null = Wait-T10Ui {
            @([T10E2e.Native]::Windows($Scope.ProcessId)) -notcontains $editorRoot
        } 'discarded editor closed'
    }
    $null = Wait-T10UiReturnList $Scope.Page
}

function Invoke-T10AdvancedUnits {
    param([Parameter(Mandatory)]$Context)
    $session = $Context.Session
    $isHistorical = $Context.Case -eq 'HistoricalUnitsAndMultiReturn'
    $seed = New-T10AdvancedUnitSeed $Context -Historical:$isHistorical
    $route = 'api/v1/documents/returns/sale'
    $scope = Open-T10AdvancedReturnPage $Context.ProcessId 'sale'
    if ($isHistorical) {
        $before = Save-T10AdvancedSnapshot $Context $seed 'before'
        $remaining = 10
        $pass = 0
        foreach ($baseCount in 2,3) {
            $pass++
            $total = 60000 * $baseCount
            $cost = 45000 * $baseCount
            $editor = New-T10AdvancedReturnEditor $scope $seed.OriginNumber "$($Context.CaseCode)-$pass"
            Assert-T10AdvancedHistoricalGrid $editor $seed $remaining
            Set-T10AdvancedQuantity $editor $Context.ProcessId ([decimal]$baseCount / $seed.Factor)
            Open-T10Ui $editor 'ReturnPreview'
            Test-T10UiAmount $editor 'ReturnTotal' $total
            Test-T10UiAmount $editor 'ReturnDebtReduction' $total
            Test-T10UiAmount $editor 'ReturnRefund' 0
            Open-T10Ui $editor 'ReturnSave'
            $notice = Wait-T10AdvancedNotice $editor 'Đã lưu nháp #*'
            if ($notice -notmatch '#([0-9]+)') { throw 'Saved return did not identify its draft.' }
            $id = [long]$Matches[1]
            $draft = Save-T10AdvancedSnapshot $Context $seed "draft-$pass" -DraftId $id
            if ($draft.docStatus -ne '0' -or [decimal]$draft.docQty -ne $baseCount -or [decimal]$draft.docTotal -ne $total -or
                [decimal]$draft.docCost -ne $cost -or $draft.returnPostKeys -ne $before.returnPostKeys) {
                throw 'Synthetic draft does not match history-derived quantity/value/cost.'
            }
            & $Context.Capture 'draft' 'sale'
            Open-T10Ui $editor 'ReturnPost'
            Invoke-T10AdvancedConfirmation $scope $editor $id $total $total 0
            $null = Wait-T10AdvancedNotice $editor 'Đã ghi sổ phiếu*'
            $posted = Save-T10AdvancedSnapshot $Context $seed "posted-$pass" -DraftId $id
            if ($posted.docStatus -ne '1' -or [decimal]$posted.docQty -ne $baseCount -or [decimal]$posted.docCost -ne $cost -or
                [decimal]$posted.stockQty -ne ([decimal]$before.stockQty + $baseCount) -or
                [decimal]$posted.stockValue -ne ([decimal]$before.stockValue + $cost) -or
                [decimal]$posted.debt -ne ([decimal]$before.debt - $total) -or $posted.cash -ne $before.cash -or
                [int]$posted.returnPostKeys -ne ([int]$before.returnPostKeys + 1)) {
                throw 'Posted balance and historical return values did not reconcile.'
            }
            $document = Invoke-T10E2eApi $session GET "$route/$id"
            $line = $document.lines[0]
            if ($line.originalLineId -ne $seed.LineId -or $line.unitId -ne $seed.UnitId -or $line.factor -ne $seed.Factor -or
                $line.productName -cne $seed.ProductName -or $line.unitName -cne $seed.UnitName -or $line.netAmount -ne $total -or $line.costAmount -ne $cost) {
                throw 'Posted API response did not preserve the original line snapshots.'
            }
            $remaining -= $baseCount
            $source = Invoke-T10E2eApi $session GET "$route/originals/$($seed.OriginId)"
            if ($source.lines[0].remainingBase -ne $remaining) { throw 'Source remaining base units differ after post.' }
            & $Context.Capture 'posted' 'sale'
            Open-T10Ui $editor 'ReturnClose'
            $editor = Open-T10AdvancedExistingReturn $scope $document.number "$($Context.CaseCode)-$pass" -Filter $document.number
            Assert-T10AdvancedHistoricalGrid $editor $seed
            $lookup = Save-T10AdvancedSnapshot $Context $seed "lookup-$pass" -DraftId $id
            Assert-T10AdvancedSnapshotEqual $posted $lookup
            & $Context.Capture 'lookup' 'sale'
            Open-T10Ui $editor 'ReturnClose'
            $before = $posted
        }
        $probe = New-T10AdvancedReturnEditor $scope $seed.OriginNumber "$($Context.CaseCode)-remaining"
        Assert-T10AdvancedHistoricalGrid $probe $seed 5
        & $Context.Capture 'unit-conversion' 'sale'
        Close-T10AdvancedExcessEditor $scope $probe
        return 'Desktop posted 0.2 and 0.3 historical cartons at factor 10. UI and API showed 8 then 5 bottles remaining. SQL reconciled returns 120000/180000 and historical cost 90000/135000 VND.'
    }

    # This independent fixture case uses a normal API post only for the prerequisite five-unit return.
    $request = @{ originalDocumentId=$seed.OriginId; businessDate=$seed.BusinessDate; note=$Context.CaseCode
        lines=@(@{ originalLineId=$seed.LineId; quantity=5 }) }
    $starter = Invoke-T10E2eApi $session POST $route -ExpectedStatus 201 -Body $request
    $posted = Invoke-T10E2eApi $session POST "$route/$($starter.id)/post" -Idempotent -Body @{ expectedVersion=$starter.rowVersion }
    $source = Invoke-T10E2eApi $session GET "$route/originals/$($seed.OriginId)"
    if ($posted.status -ne 1 -or $source.lines[0].remainingBase -ne 5) { throw 'Excess case prerequisite was not met.' }
    $before = Save-T10AdvancedSnapshot $Context $seed 'before-excess'
    $editor = New-T10AdvancedReturnEditor $scope $seed.OriginNumber "$($Context.CaseCode)-blocked"
    Assert-T10AdvancedHistoricalGrid $editor $seed 5
    Set-T10AdvancedQuantity $editor $Context.ProcessId 6
    Open-T10Ui $editor 'ReturnPreview'
    $null = Wait-T10AdvancedNotice $editor 'Lượng trả vượt lượng còn được trả*'
    & $Context.Capture 'draft' 'sale'
    $request.lines[0].quantity = 6
    $problem = Invoke-T10E2eApi $session POST "$route/preview" -ExpectedStatus 409 -Body $request
    if ($problem.code -cne 'return_quantity_exceeds_remaining') { throw 'The API rejected excess quantity with an unexpected code.' }
    $after = Save-T10AdvancedSnapshot $Context $seed 'after-excess'
    Assert-T10AdvancedSnapshotEqual $before $after
    Close-T10AdvancedExcessEditor $scope $editor
    return 'Desktop displayed the excess quantity warning for six bottles with five remaining. API preview returned 409 return_quantity_exceeds_remaining. SQL snapshots match.'
}
