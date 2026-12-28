#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^SalesManagement_T04_T10_[0-9]{17}$')][string]$Database,
    [Parameter(Mandatory)][ValidatePattern('^QA10-[A-Z0-9]{2,16}-[0-9]{14}$')][string]$CaseCode,
    [Parameter(Mandatory)][ValidateSet('SaleDebt','SaleRefund','PurchaseDebt','PurchaseRefund')][string]$Scenario,
    [Parameter(Mandatory)][ValidateSet('before','draft','blocked','posted','lookup','recovered')][string]$Stage,
    [ValidatePattern('^(?:T04-FIXTURE-ADMIN|QA10[A-Z0-9_-]{1,36})$')][string]$ActorLogin = 'T04-FIXTURE-ADMIN'
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (-not $IsWindows) { throw 'Windows is required.' }
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$folder = Join-Path $root "artifacts/t10-desktop-qa/$Database"
$launchFile = if (Test-Path -LiteralPath $folder -PathType Container) {
    Get-ChildItem -LiteralPath $folder -File -Filter 'launch-*.json' |
        Sort-Object Name -Descending | Select-Object -First 1
}
if (-not $launchFile) { throw 'Launch the guarded T10 Desktop session first.' }
$launch = Get-Content -LiteralPath $launchFile.FullName -Raw | ConvertFrom-Json
if ($launch.database -cne $Database -or $launch.apiUrl -cnotmatch '\Ahttps://localhost:[0-9]{1,5}\z') {
    throw 'Invalid T10 launch evidence.'
}
$bootstrap = Join-Path $root "artifacts/test-results/t10-desktop-auth-$Database.trx"
[xml]$report = Get-Content -LiteralPath $bootstrap -Raw
$tests = @($report.TestRun.Results.UnitTestResult)
if ($tests.Count -ne 1 -or $tests[0].outcome -ne 'Passed' -or
    $tests[0].testName -notlike '*AuthAndAdministrationUseSqlServerPermissionsAndSessionState*') {
    throw 'Verified T10 QA bootstrap evidence is required.'
}

$prefix = Join-Path $folder "t10-$Scenario-$CaseCode"
$path = "$prefix-$Stage.json"
if (Test-Path -LiteralPath $path) { throw 'Evidence exists. Use a new QA case.' }
$previousStage = @{ draft = 'before'; blocked = 'draft'; posted = 'draft'; lookup = 'posted'; recovered = 'lookup' }[$Stage]
$previous = if ($previousStage) {
    Get-Content -LiteralPath "$prefix-$previousStage.json" -Raw | ConvertFrom-Json -AsHashtable
}
if ($previousStage -and ($previous.database -cne $Database -or $previous.caseCode -cne $CaseCode -or
    $previous.stage -cne $previousStage -or $previous.scenario -cne $Scenario -or -not $previous.passed)) {
    throw 'Invalid previous snapshot.'
}
$isSale = $Scenario -like 'Sale*'
$refund = $Scenario -like '*Refund'
$kind = if ($isSale) { 3 } else { 4 }
$originKind = $kind - 2
$movementKind = $kind + 1
$cashPurpose = if ($isSale) { 7 } else { 8 }
$cashDirection = if ($isSale) { 2 } else { 1 }
$action = if ($isSale) { 'SaleReturnPosted' } else { 'PurchaseReturnPosted' }

# SQL inputs are fixed, numeric, or allowlisted above. Only SELECT and local
# variables are used. Snapshots contain no logins, tokens, keys, or party details.
$sql = @"
SET NOCOUNT ON;
IF UPPER(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI' OR DB_NAME() <> N'$Database'
    THROW 51000, 'Unexpected fixture identity.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE')
    THROW 51000, 'Expected encrypted TCP.', 1;
IF (SELECT COUNT(*) FROM dbo.Stores) <> 1 OR
   (SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id=SCHEMA_ID('dbo')) <> 5 OR
   (SELECT COUNT(*) FROM dbo.Users WHERE UsernameNormalized=N'T04-FIXTURE-ADMIN' AND IsActive=1 AND MustChangePassword=0) <> 1
    THROW 51000, 'Missing T10 schema or ready QA administrator.', 1;

SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRANSACTION;
DECLARE @store bigint=(SELECT Id FROM dbo.Stores), @code nvarchar(50)=N'$CaseCode';
DECLARE @product bigint=(SELECT Id FROM dbo.Products WHERE StoreId=@store AND Code=@code AND IsActive=1),
        @warehouse bigint=(SELECT Id FROM dbo.Warehouses WHERE StoreId=@store AND Code=@code AND IsActive=1),
        @partner bigint=(SELECT Id FROM dbo.Partners WHERE StoreId=@store AND Code=@code AND IsActive=1),
        @cash bigint=(SELECT Id FROM dbo.CashAccounts WHERE StoreId=@store AND Code=@code AND Method=1 AND IsActive=1),
        @actor bigint=(SELECT Id FROM dbo.Users WHERE UsernameNormalized=UPPER(N'$ActorLogin') AND IsActive=1 AND MustChangePassword=0);
IF @product IS NULL OR @warehouse IS NULL OR @partner IS NULL OR @cash IS NULL OR @actor IS NULL
    THROW 51001, 'Missing synthetic T10 catalog objects or expected QA actor.', 1;
IF NOT EXISTS (SELECT 1 FROM dbo.Partners WHERE StoreId=@store AND Id=@partner AND $originKind=1 AND IsCustomer=1
              UNION ALL SELECT 1 FROM dbo.Partners WHERE StoreId=@store AND Id=@partner AND $originKind=2 AND IsSupplier=1)
    THROW 51001, 'Synthetic partner has the wrong role.', 1;
IF (SELECT COUNT(*) FROM dbo.Documents WHERE StoreId=@store AND DocType=$originKind AND Note=@code AND PartnerId=@partner AND Status=1) <> 1
    THROW 51002, 'Expected one posted source document for this synthetic case.', 1;
DECLARE @source bigint=(SELECT Id FROM dbo.Documents WHERE StoreId=@store AND DocType=$originKind AND Note=@code AND PartnerId=@partner AND Status=1);
IF (SELECT COUNT(*) FROM dbo.Documents WHERE StoreId=@store AND OriginalDocumentId=@source) > 1
    THROW 51002, 'Use only one return for the standard snapshot case.', 1;
DECLARE @doc bigint=(SELECT Id FROM dbo.Documents WHERE StoreId=@store AND DocType=$kind AND OriginalDocumentId=@source AND Note=@code AND PartnerId=@partner);
IF EXISTS (SELECT 1 FROM dbo.Documents WHERE StoreId=@store AND (PartnerId=@partner OR Note=@code OR OriginalDocumentId=@source)
           AND Id<>@source AND Id<>COALESCE(@doc,0))
    THROW 51002, 'Unexpected document for the synthetic case.', 1;
DECLARE @sourceLine bigint=(SELECT Id FROM dbo.DocumentLines WHERE StoreId=@store AND DocumentId=@source AND ProductId=@product AND WarehouseId=@warehouse);
IF @sourceLine IS NULL OR (SELECT COUNT(*) FROM dbo.DocumentLines WHERE StoreId=@store AND DocumentId=@source)<>1
    THROW 51002, 'Expected one synthetic source line.', 1;
DECLARE @debt bigint=(SELECT Id FROM dbo.DebtItems WHERE StoreId=@store AND SourceDocumentId=@source AND Direction=$originKind);
IF @debt IS NULL THROW 51003, 'Source debt item is missing.', 1;
DECLARE @year int=(SELECT YEAR(BusinessDate) FROM dbo.Documents WHERE StoreId=@store AND Id=COALESCE(@doc,@source));
DECLARE @payment bigint=(SELECT Id FROM dbo.Payments WHERE StoreId=@store AND SourceDocumentId=@doc AND CashAccountId=@cash);
DECLARE @postedBy bigint=(SELECT PostedBy FROM dbo.Documents WHERE StoreId=@store AND Id=@doc);
-- Cast rowversion to binary first so the conversion emits hex text for SQLCMD.
SELECT CONCAT('metric:store=',@store)
UNION ALL SELECT CONCAT('metric:source=',@source)
UNION ALL SELECT CONCAT('metric:sourceLine=',@sourceLine)
UNION ALL SELECT CONCAT('metric:sourceVersion=',(SELECT CONVERT(varchar(18),CONVERT(binary(8),RowVersion),1) FROM dbo.Documents WHERE StoreId=@store AND Id=@source))
UNION ALL SELECT CONCAT('metric:sourceTotal=',(SELECT Total FROM dbo.Documents WHERE StoreId=@store AND Id=@source))
UNION ALL SELECT CONCAT('metric:sourcePaid=',(SELECT PaidAtPosting FROM dbo.Documents WHERE StoreId=@store AND Id=@source))
UNION ALL SELECT CONCAT('metric:sourceQty=',(SELECT QuantityBase FROM dbo.DocumentLines WHERE StoreId=@store AND Id=@sourceLine))
UNION ALL SELECT CONCAT('metric:sourceCost=',COALESCE((SELECT CostAmount FROM dbo.DocumentLines WHERE StoreId=@store AND Id=@sourceLine),0))
UNION ALL SELECT CONCAT('metric:product=',@product)
UNION ALL SELECT CONCAT('metric:warehouse=',@warehouse)
UNION ALL SELECT CONCAT('metric:partner=',@partner)
UNION ALL SELECT CONCAT('metric:cashAccount=',@cash)
UNION ALL SELECT CONCAT('metric:debtItem=',@debt)
UNION ALL SELECT CONCAT('metric:year=',@year)
UNION ALL SELECT CONCAT('metric:originalDebt=',(SELECT OriginalAmount FROM dbo.DebtItems WHERE StoreId=@store AND Id=@debt))
UNION ALL SELECT CONCAT('metric:debt=',(SELECT OutstandingAmount FROM dbo.DebtItems WHERE StoreId=@store AND Id=@debt))
UNION ALL SELECT CONCAT('metric:debtLedger=',COALESCE((SELECT SUM(AmountDelta) FROM dbo.DebtMovements WHERE StoreId=@store AND DebtItemId=@debt),0))
UNION ALL SELECT CONCAT('metric:debtCount=',(SELECT COUNT(*) FROM dbo.DebtMovements WHERE StoreId=@store AND DebtItemId=@debt))
UNION ALL SELECT CONCAT('metric:cash=',COALESCE((SELECT BalanceVnd FROM dbo.CashBalances WHERE CashAccountId=@cash),0))
UNION ALL SELECT CONCAT('metric:cashLedger=',COALESCE((SELECT SUM(AmountDelta) FROM dbo.CashMovements WHERE StoreId=@store AND CashAccountId=@cash),0))
UNION ALL SELECT CONCAT('metric:cashCount=',(SELECT COUNT(*) FROM dbo.CashMovements WHERE StoreId=@store AND CashAccountId=@cash))
UNION ALL SELECT CONCAT('metric:stockQty=',COALESCE((SELECT QuantityBase FROM dbo.StockBalances WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockValue=',COALESCE((SELECT ValueVnd FROM dbo.StockBalances WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockLedgerQty=',COALESCE((SELECT SUM(QuantityDelta) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockLedgerValue=',COALESCE((SELECT SUM(ValueDelta) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockCount=',(SELECT COUNT(*) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse))
UNION ALL SELECT CONCAT('metric:doc=',COALESCE(@doc,0))
UNION ALL SELECT CONCAT('metric:docNumber=',COALESCE((SELECT Number FROM dbo.Documents WHERE StoreId=@store AND Id=@doc),N'NONE'))
UNION ALL SELECT CONCAT('metric:docStatus=',COALESCE((SELECT Status FROM dbo.Documents WHERE StoreId=@store AND Id=@doc),-1))
UNION ALL SELECT CONCAT('metric:docVersion=',COALESCE((SELECT CONVERT(varchar(18),CONVERT(binary(8),RowVersion),1) FROM dbo.Documents WHERE StoreId=@store AND Id=@doc),'NONE'))
UNION ALL SELECT CONCAT('metric:docTotal=',COALESCE((SELECT Total FROM dbo.Documents WHERE StoreId=@store AND Id=@doc),0))
UNION ALL SELECT CONCAT('metric:docCash=',COALESCE((SELECT PaidAtPosting FROM dbo.Documents WHERE StoreId=@store AND Id=@doc),0))
UNION ALL SELECT CONCAT('metric:docActor=',COALESCE(@postedBy,0))
UNION ALL SELECT CONCAT('metric:matchesActor=',IIF(@postedBy=@actor,1,0))
UNION ALL SELECT CONCAT('metric:returnLineCount=',(SELECT COUNT(*) FROM dbo.DocumentLines WHERE StoreId=@store AND DocumentId=@doc))
UNION ALL SELECT CONCAT('metric:returnLineMatch=',(SELECT COUNT(*) FROM dbo.DocumentLines l JOIN dbo.DocumentLines s ON s.StoreId=l.StoreId AND s.Id=@sourceLine
    WHERE l.StoreId=@store AND l.DocumentId=@doc AND l.OriginalLineId=s.Id AND l.ProductId=s.ProductId AND l.WarehouseId=s.WarehouseId
      AND l.UnitId=s.UnitId AND l.UnitNameSnapshot=s.UnitNameSnapshot AND l.FactorSnapshot=s.FactorSnapshot AND l.QuantityBase=2))
UNION ALL SELECT CONCAT('metric:returnCost=',COALESCE((SELECT SUM(CostAmount) FROM dbo.DocumentLines WHERE StoreId=@store AND DocumentId=@doc),0))
UNION ALL SELECT CONCAT('metric:returnRevenue=',COALESCE((SELECT SUM(NetRevenue) FROM dbo.vw_SalesProfitMovements WHERE StoreId=@store AND DocumentId=@doc),0))
UNION ALL SELECT CONCAT('metric:returnProfitCost=',COALESCE((SELECT SUM(CostOfGoodsSold) FROM dbo.vw_SalesProfitMovements WHERE StoreId=@store AND DocumentId=@doc),0))
UNION ALL SELECT CONCAT('metric:docStockCount=',(SELECT COUNT(*) FROM dbo.StockMovements m JOIN dbo.DocumentLines l ON l.StoreId=m.StoreId AND l.Id=m.DocumentLineId
    WHERE m.StoreId=@store AND l.DocumentId=@doc AND m.MovementType=$movementKind AND m.UserId=@postedBy))
UNION ALL SELECT CONCAT('metric:docStockQty=',COALESCE((SELECT SUM(m.QuantityDelta) FROM dbo.StockMovements m JOIN dbo.DocumentLines l ON l.StoreId=m.StoreId AND l.Id=m.DocumentLineId
    WHERE m.StoreId=@store AND l.DocumentId=@doc AND m.ProductId=@product AND m.WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:docStockVal=',COALESCE((SELECT SUM(m.ValueDelta) FROM dbo.StockMovements m JOIN dbo.DocumentLines l ON l.StoreId=m.StoreId AND l.Id=m.DocumentLineId
    WHERE m.StoreId=@store AND l.DocumentId=@doc AND m.ProductId=@product AND m.WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:docDebtCount=',(SELECT COUNT(*) FROM dbo.DebtMovements WHERE StoreId=@store AND SourceDocumentId=@doc
    AND DebtItemId=@debt AND MovementType=4 AND UserId=@postedBy))
UNION ALL SELECT CONCAT('metric:docDebt=',COALESCE((SELECT SUM(AmountDelta) FROM dbo.DebtMovements WHERE StoreId=@store AND SourceDocumentId=@doc),0))
UNION ALL SELECT CONCAT('metric:paymentCount=',(SELECT COUNT(*) FROM dbo.Payments WHERE StoreId=@store AND SourceDocumentId=@doc))
UNION ALL SELECT CONCAT('metric:paymentNumber=',COALESCE((SELECT Number FROM dbo.Payments WHERE StoreId=@store AND Id=@payment),N'NONE'))
UNION ALL SELECT CONCAT('metric:paymentAmount=',COALESCE((SELECT Amount FROM dbo.Payments WHERE StoreId=@store AND Id=@payment),0))
UNION ALL SELECT CONCAT('metric:paymentMatch=',(SELECT COUNT(*) FROM dbo.Payments WHERE StoreId=@store AND Id=@payment AND Status=1
    AND Purpose=$cashPurpose AND Direction=$cashDirection AND PostedByUserId=@postedBy AND PartnerId=@partner))
UNION ALL SELECT CONCAT('metric:docCashCount=',(SELECT COUNT(*) FROM dbo.CashMovements WHERE StoreId=@store AND PaymentId=@payment AND CashAccountId=@cash AND UserId=@postedBy))
UNION ALL SELECT CONCAT('metric:docCashDelta=',COALESCE((SELECT SUM(AmountDelta) FROM dbo.CashMovements WHERE StoreId=@store AND PaymentId=@payment AND CashAccountId=@cash),0))
UNION ALL SELECT CONCAT('metric:auditCount=',(SELECT COUNT(*) FROM dbo.AuditLogs WHERE StoreId=@store AND EntityType='Document' AND EntityId=@doc AND [Action]='$action'))
UNION ALL SELECT CONCAT('metric:auditMatch=',(SELECT COUNT(*) FROM dbo.AuditLogs WHERE StoreId=@store AND EntityType='Document' AND EntityId=@doc AND [Action]='$action' AND UserId=@postedBy))
UNION ALL SELECT CONCAT('metric:idempotencyCount=',(SELECT COUNT(*) FROM dbo.IdempotencyRequests WHERE StoreId=@store AND Operation='return.post' AND ResultRef=CONVERT(nvarchar(30),@doc)))
UNION ALL SELECT CONCAT('metric:idempotencyMatch=',(SELECT COUNT(*) FROM dbo.IdempotencyRequests WHERE StoreId=@store AND Operation='return.post'
    AND ResultRef=CONVERT(nvarchar(30),@doc) AND StatusCode=200 AND UserId=@postedBy AND TRY_CONVERT(bigint,JSON_VALUE(ResultJson,'$.document.id'))=@doc))
UNION ALL SELECT CONCAT('metric:counter_',DocType,'_',BusinessYear,'=',NextNumber) FROM dbo.DocumentCounters WHERE StoreId=@store;
COMMIT;
"@
$rows = & sqlcmd -S 'tcp:TUAN-VI\MSI' -d $Database -E -N -b -l 5 -t 20 -h -1 -W -w 65535 -Q $sql
if ($LASTEXITCODE -ne 0) { throw 'Read-only TCP/TLS fixture or SQL check failed. No snapshot saved.' }
$metrics = [ordered]@{}
foreach ($row in $rows) {
    if ($row -match '^metric:([A-Za-z0-9_]+)=(.+?)\s*$') {
        if ($metrics.Contains($Matches[1])) { throw 'Duplicate metric.' }
        $metrics[$Matches[1]] = $Matches[2]
    }
}
if ($metrics.year -notmatch '^\d{4}$') { throw 'Missing SQL snapshot.' }
$errors = [Collections.Generic.List[string]]::new()
function Expect([string]$Name, $Value) {
    if (-not $metrics.Contains($Name)) { $errors.Add("Missing $Name"); return }
    $actual = $metrics[$Name]
    $match = if ($Value -is [string]) { $actual -ceq $Value } else {
        [decimal]::Parse($actual, [Globalization.CultureInfo]::InvariantCulture) -eq [decimal]$Value
    }
    if (-not $match) { $errors.Add("$Name expected $Value, actual $actual") }
}

$isPosted = $Stage -in @('posted','lookup','recovered')
$present = $Stage -ne 'before'
$hasPayment = $isPosted -and $refund
$year = $metrics.year
$docCounter = "counter_${kind}_$year"
$cashDocType = if ($isSale) { 6 } else { 5 }
$cashCounter = "counter_${cashDocType}_$year"
foreach ($counter in @($docCounter,$cashCounter)) {
    if (-not $metrics.Contains($counter)) { $metrics[$counter] = '1' }
}

$sourcePaid = switch ($Scenario) { SaleRefund { 180000 }; PurchaseRefund { 450000 }; default { 0 } }
$sourceTotal = if ($isSale) { 240000 } else { 500000 }
$debtBefore = $sourceTotal - $sourcePaid
$total = if ($isSale) { 120000 } else { 100000 }
$debtReduction = [math]::Min($total, $debtBefore)
$cashAmount = $total - $debtReduction
$cashBefore = if ($isSale) { 1000000 + $sourcePaid } else { 1000000 - $sourcePaid }
$cashDelta = if ($isSale) { -$cashAmount } else { $cashAmount }
$stockQtyBefore = if ($isSale) { 16 } else { 20 }
$stockValueBefore = if ($isSale) { 720000 } else { 900000 }
$qtyDelta = if ($isSale) { 2 } else { -2 }
$valueDelta = if ($isSale) { 90000 } else { -90000 }
$expectedQty = $stockQtyBefore + $qtyDelta * [int]$isPosted
$expectedValue = $stockValueBefore + $valueDelta * [int]$isPosted
$expectedDebt = $debtBefore - $debtReduction * [int]$isPosted
$expectedCash = $cashBefore + $cashDelta * [int]$isPosted

$expected = @{
    sourceTotal = $sourceTotal; sourcePaid = $sourcePaid; sourceQty = $(if ($isSale) { 4 } else { 10 });
    originalDebt = $debtBefore; debt = $expectedDebt; debtLedger = $expectedDebt; debtCount = 1 + [int]$isPosted;
    cash = $expectedCash; cashLedger = $expectedCash; cashCount = 1 + [int]$refund + [int]$hasPayment;
    stockQty = $expectedQty; stockLedgerQty = $expectedQty; stockValue = $expectedValue; stockLedgerValue = $expectedValue;
    stockCount = 2 + [int]$isPosted; docStatus = $(if ($present) { [int]$isPosted } else { -1 });
    docTotal = $total * [int]$present; docCash = $cashAmount * [int]$isPosted; matchesActor = [int]$isPosted;
    returnLineCount = [int]$present; returnLineMatch = [int]$present;
    returnRevenue = -$total * [int]($isSale -and $isPosted); returnProfitCost = -90000 * [int]($isSale -and $isPosted);
    docStockCount = [int]$isPosted; docStockQty = $qtyDelta * [int]$isPosted; docStockVal = $valueDelta * [int]$isPosted;
    docDebtCount = [int]$isPosted; docDebt = -$debtReduction * [int]$isPosted;
    paymentCount = [int]$hasPayment; paymentAmount = $cashAmount * [int]$hasPayment; paymentMatch = [int]$hasPayment;
    docCashCount = [int]$hasPayment; docCashDelta = $cashDelta * [int]$hasPayment;
    auditCount = [int]$isPosted; auditMatch = [int]$isPosted; idempotencyCount = [int]$isPosted; idempotencyMatch = [int]$isPosted;
}
foreach ($entry in $expected.GetEnumerator()) { Expect $entry.Key $entry.Value }
if ($isSale) { Expect sourceCost 180000 }
if ($isPosted) { Expect returnCost 90000 }
if (-not $isPosted) { Expect docNumber 'NONE'; Expect docActor 0 }
if (-not $hasPayment) { Expect paymentNumber 'NONE' }
if ($metrics.sourceVersion -notmatch '^0x[0-9A-Fa-f]{16}$') { $errors.Add('Missing source document rowversion.') }
if ($present) {
    if ([long]$metrics.doc -le 0 -or $metrics.docVersion -notmatch '^0x[0-9A-Fa-f]{16}$') {
        $errors.Add('Missing return document or rowversion.')
    }
} else {
    Expect doc 0
    Expect docVersion 'NONE'
}
if ($previous) {
    foreach ($field in @('store','source','sourceLine','sourceVersion','product','warehouse','partner','cashAccount','debtItem','year')) {
        Expect $field ([string]$previous.metrics[$field])
    }
    if ($Stage -ne 'draft') { Expect doc ([string]$previous.metrics.doc) }
    $counterKeys = @($previous.metrics.Keys) + @($metrics.Keys) |
        Where-Object { $_ -like 'counter_*' } | Sort-Object -Unique
    foreach ($name in $counterKeys) {
        if (-not $previous.metrics.Contains($name)) { $errors.Add("Unexpected counter $name"); continue }
        $increment = $Stage -eq 'posted' -and ($name -eq $docCounter -or ($hasPayment -and $name -eq $cashCounter))
        Expect $name ([long]$previous.metrics[$name] + [int]$increment)
    }
    if ($Stage -eq 'posted') {
        if ($metrics.docVersion -ceq $previous.metrics.docVersion) { $errors.Add('Post must change rowversion.') }
        $docPrefix = if ($isSale) { 'TBH' } else { 'TMH' }
        Expect docNumber ('{0}-{1}-{2:D6}' -f $docPrefix,$year,[long]$previous.metrics[$docCounter])
        if ($hasPayment) {
            $paymentPrefix = if ($isSale) { 'PC' } else { 'PT' }
            Expect paymentNumber ('{0}-{1}-{2:D6}' -f $paymentPrefix,$year,[long]$previous.metrics[$cashCounter])
        }
    }
    if ($Stage -in @('blocked','lookup','recovered')) {
        foreach ($key in $previous.metrics.Keys) { Expect $key ([string]$previous.metrics[$key]) }
    }
}
$result = [ordered]@{
    database = $Database; caseCode = $CaseCode; scenario = $Scenario; stage = $Stage
    capturedAt = [datetime]::UtcNow.ToString('o'); source = 'Read-only SQL Server TCP/TLS'
    launch = $launchFile.Name; metrics = $metrics; errors = $errors.ToArray(); passed = ($errors.Count -eq 0)
}
$stream = [IO.File]::Open($path, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write)
try {
    $writer = [IO.StreamWriter]::new($stream, [Text.UTF8Encoding]::new($false))
    try { $writer.WriteLine(($result | ConvertTo-Json -Depth 6)) } finally { $writer.Dispose() }
} finally { $stream.Dispose() }
if ($errors.Count) { throw "FAIL: $($errors -join '; '). Evidence: $path" }
Write-Host "PASS $Stage : $path"
