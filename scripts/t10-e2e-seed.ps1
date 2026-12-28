#Requires -Version 7.4

function Invoke-T10E2eApi {
    param(
        [Parameter(Mandatory)]$Session,
        [Parameter(Mandatory)][ValidateSet('GET','POST','PATCH','PUT')][string]$Method,
        [Parameter(Mandatory)][string]$Path,
        [object]$Body,
        [int]$ExpectedStatus = 200,
        [switch]$Idempotent
    )

    if ($Path -cnotmatch '\Aapi/v1/[a-zA-Z0-9/?=&%-]+\z') { throw 'Invalid QA API route.' }
    $uri = [uri]::new($Session.ApiUrl, $Path)
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::new($Method), $uri)
    $response = $null
    try {
        if ($Session.AccessToken) {
            $request.Headers.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Session.AccessToken)
        }
        if ($Idempotent) { $request.Headers.Add('Idempotency-Key', [guid]::NewGuid().ToString('D')) }
        if ($null -ne $Body) {
            $request.Content = [Net.Http.StringContent]::new(
                (ConvertTo-Json -InputObject $Body -Depth 12 -Compress), [Text.Encoding]::UTF8, 'application/json')
        }
        try {
            $response = $Session.Client.SendAsync($request).GetAwaiter().GetResult()
        } catch {
            $Session.HttpResults.Add([ordered]@{ Method = $Method; Path = $Path; Expected = $ExpectedStatus; Status = $null })
            throw "HTTPS QA request failed for $Method $Path. No automatic retry was performed."
        }
        $status = [int]$response.StatusCode
        $Session.HttpResults.Add([ordered]@{ Method = $Method; Path = $Path; Expected = $ExpectedStatus; Status = $status })
        if ($status -ne $ExpectedStatus) { throw "HTTPS QA request $Method $Path returned $status, expected $ExpectedStatus." }
        if ($status -ne 204) {
            try {
                $content = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
                if ($status -ge 400 -and [string]::IsNullOrWhiteSpace($content)) { return }
                ConvertFrom-Json -InputObject $content -Depth 32
            } catch { throw "Invalid JSON received from $Method $Path." }
        }
    } finally {
        if ($response) { $response.Dispose() }
        $request.Dispose()
    }
}

function New-T10E2eApiSession {
    param(
        [Parameter(Mandatory)][uri]$ApiUrl,
        [Parameter(Mandatory)][securestring]$Password,
        [string]$Username = 't04-fixture-admin'
    )
    if ($ApiUrl.OriginalString -cnotmatch '\Ahttps://localhost:[0-9]{1,5}/?\z' -or $ApiUrl.IsDefaultPort) {
        throw 'QA API must use the verified HTTPS localhost launcher endpoint.'
    }
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $handler.UseProxy = $false
    $client = [Net.Http.HttpClient]::new($handler, $true)
    $client.Timeout = [TimeSpan]::FromSeconds(25)
    $client.MaxResponseContentBufferSize = 4MB
    $session = [pscustomobject]@{
        Client = $client; ApiUrl = $ApiUrl; AccessToken = $null
        HttpResults = [Collections.Generic.List[object]]::new()
    }
    try {
        $login = Invoke-T10E2eApi $session POST 'api/v1/auth/login' -Body @{
            username = $Username; password = [Net.NetworkCredential]::new('', $Password).Password
        }
        if ($login.mustChangePassword -or [string]::IsNullOrWhiteSpace($login.accessToken)) {
            throw 'QA Admin session is unavailable or requires a password change.'
        }
        $session.AccessToken = $login.accessToken
        $login = $null
        $profile = Invoke-T10E2eApi $session GET 'api/v1/auth/me'
        if ($profile.roleCodes -cnotcontains 'Admin' -or $profile.username -ine $Username) {
            throw 'The session does not match the expected QA Admin.'
        }
        return $session
    } catch {
        $client.Dispose()
        throw
    }
}

function New-T10E2eScenarioSeed {
    param(
        [Parameter(Mandatory)]$Session,
        [Parameter(Mandatory)][ValidateSet('SaleDebt','SaleRefund','PurchaseDebt','PurchaseRefund')][string]$Scenario,
        [Parameter(Mandatory)][ValidatePattern('\AQA10-[A-Z0-9]{2,16}-[0-9]{14}\z')][string]$CaseCode
    )
    $isSale = $Scenario -like 'Sale*'
    $hasRefund = $Scenario -like '*Refund'
    $kind = if ($isSale) { 'sale' } else { 'purchase' }
    $quantity = if ($isSale) { 4 } else { 10 }
    $price = if ($isSale) { 60000 } else { 50000 }
    $paid = switch ($Scenario) { 'SaleRefund' { 180000 } 'PurchaseRefund' { 450000 } default { 0 } }
    $openingQuantity = if ($isSale) { 20 } else { 10 }
    $openingValue = if ($isSale) { 900000 } else { 400000 }
    $date = [datetime]::UtcNow.AddHours(7).ToString('yyyy-MM-dd', [Globalization.CultureInfo]::InvariantCulture)

    $unitPage = Invoke-T10E2eApi $Session GET 'api/v1/units?search=CHAI&isActive=true'
    $units = @($unitPage.items | Where-Object code -CEQ 'CHAI')
    if ($units.Count -ne 1 -or $units[0].id -le 0) { throw 'Exact active CHAI base unit was not found in QA.' }
    $unitId = $units[0].id
    $warehouse = Invoke-T10E2eApi $Session POST 'api/v1/warehouses' -ExpectedStatus 201 -Body @{
        code = $CaseCode; name = $CaseCode; isActive = $true
    }
    $product = Invoke-T10E2eApi $Session POST 'api/v1/products' -ExpectedStatus 201 -Body @{
        code = $CaseCode; name = "Sản phẩm giả lập nghiệm thu trả hàng dùng tên dài để kiểm tra tooltip $CaseCode"
        baseUnitId = $unitId; defaultSalePrice = 60000; minStockBase = 0; isActive = $true; units = @()
    }
    $partner = Invoke-T10E2eApi $Session POST 'api/v1/partners' -ExpectedStatus 201 -Body @{
        code = $CaseCode; fullName = $CaseCode; isCustomer = $isSale; isSupplier = -not $isSale; isActive = $true
    }
    $cash = Invoke-T10E2eApi $Session POST 'api/v1/cash-accounts' -ExpectedStatus 201 -Body @{
        code = $CaseCode; name = $CaseCode; method = 1; isActive = $true
    }
    foreach ($item in @($warehouse, $product, $partner, $cash)) {
        if ($item.id -le 0 -or $item.code -cne $CaseCode) { throw 'Created catalog item does not match the QA marker.' }
    }

    $opening = Invoke-T10E2eApi $Session POST 'api/v1/opening-batches' -ExpectedStatus 201 -Body @{
        businessDate = $date; note = $CaseCode
        lines = @(
            @{ kind = 1; productId = $product.id; warehouseId = $warehouse.id; unitId = $unitId; quantityEntered = $openingQuantity; valueVnd = $openingValue }
            @{ kind = 4; cashAccountId = $cash.id; valueVnd = 1000000 }
        )
    }
    if ($opening.batch.id -le 0 -or -not $opening.batch.rowVersion -or $opening.totals.validCount -ne 2) {
        throw 'Opening preview did not validate both QA lines.'
    }
    $batch = Invoke-T10E2eApi $Session POST "api/v1/opening-batches/$($opening.batch.id)/post" -Idempotent -Body @{
        expectedVersion = $opening.batch.rowVersion
    }
    if ($batch.id -ne $opening.batch.id -or $batch.status -ne 1) { throw 'Expected QA opening batch was not Posted.' }

    $draft = Invoke-T10E2eApi $Session POST 'api/v1/documents' -ExpectedStatus 201 -Body @{
        docType = $kind; businessDate = $date; note = $CaseCode; partnerId = $partner.id
        paidAmount = $paid; cashAccountId = $(if ($paid) { $cash.id } else { $null })
        lines = @(@{ productId = $product.id; warehouseId = $warehouse.id; unitId = $unitId; quantity = $quantity; unitPrice = $price })
    }
    if ($draft.id -le 0 -or -not $draft.rowVersion -or $draft.note -cne $CaseCode -or $draft.status -ne 0) {
        throw 'Expected QA source invoice draft was not created.'
    }
    $origin = Invoke-T10E2eApi $Session POST "api/v1/documents/$($draft.id)/post" -Idempotent -Body @{
        expectedVersion = $draft.rowVersion
    }
    $expectedOutstanding = $quantity * $price - $paid
    if ($origin.status -ne 1 -or $origin.id -ne $draft.id -or $origin.note -cne $CaseCode -or
        $origin.partnerId -ne $partner.id -or $origin.total -ne ($quantity * $price) -or $origin.paidAmount -ne $paid -or
        $origin.outstandingAmount -ne $expectedOutstanding -or @($origin.lines).Count -ne 1 -or
        $origin.lines[0].productId -ne $product.id -or $origin.lines[0].warehouseId -ne $warehouse.id -or
        $origin.lines[0].quantityBase -ne $quantity -or [string]::IsNullOrWhiteSpace($origin.number)) {
        throw 'Posted QA invoice does not match the seeded scenario.'
    }

    $total = 2 * $price
    $reduction = [math]::Min($total, $expectedOutstanding)
    [pscustomobject]@{
        Method = 'API HTTPS'; Scenario = $Scenario; Kind = $kind; CaseCode = $CaseCode; BusinessDate = $date
        OriginId = $origin.id; OriginNumber = $origin.number; OpeningBatchId = $batch.id
        WarehouseId = $warehouse.id; ProductId = $product.id; PartnerId = $partner.id
        CashAccountId = $cash.id; CashAccountName = $CaseCode; UnitName = $units[0].name
        OriginQuantity = $quantity; Quantity = 2; HasRefund = $hasRefund
        ExpectedTotal = $total; ExpectedOriginalOutstanding = $expectedOutstanding
        ExpectedDebtReduction = $reduction; ExpectedRefund = $total - $reduction
    }
}
