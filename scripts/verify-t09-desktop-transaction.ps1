#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^SalesManagement_T04_T09_[0-9]{17}$')][string]$Database,
    [Parameter(Mandatory)][ValidatePattern('^QA09-FINAL-[0-9]{14}$')][string]$CaseCode,
    [Parameter(Mandatory)][ValidateSet('before','draft','posted','lookup','recovered')][string]$Stage
)
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$folder = Join-Path $root "artifacts/t09-desktop-qa/$Database"
$prefix = Join-Path $folder "t09-tst06-$CaseCode"
$path = "$prefix-$Stage.json"
if (-not (Test-Path -LiteralPath $folder -PathType Container)) { throw 'Run the guarded T09 published Desktop launcher first.' }
if (Test-Path -LiteralPath $path) { throw 'Evidence exists; use a new QA case, do not overwrite.' }
$previousStage = @{draft='before';posted='draft';lookup='posted';recovered='lookup'}[$Stage]
$previous = $null
if ($previousStage) {
    $previous = Get-Content -Raw -LiteralPath "$prefix-$previousStage.json" | ConvertFrom-Json -AsHashtable
    if ($previous.database -ne $Database -or $previous.caseCode -ne $CaseCode -or $previous.stage -ne $previousStage -or -not $previous.passed) { throw 'Invalid previous stage.' }
}
# The validated case code is identical for four newly created QA catalog objects.
# All SQL is read-only; never select credentials, session tokens, request keys/hashes or customer information.
$sql = @"
SET NOCOUNT ON;
IF UPPER(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI' OR DB_NAME() <> N'$Database'
    THROW 51000, 'Unexpected fixture identity.', 1;
IF NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE')
    THROW 51000, 'Expected encrypted TCP.', 1;
IF (SELECT COUNT(*) FROM sys.tables WHERE schema_id=SCHEMA_ID('dbo')) <> 35 OR
   (SELECT COUNT(*) FROM sys.views WHERE schema_id=SCHEMA_ID('dbo')) <> 5 OR
   (SELECT COUNT(*) FROM dbo.Stores) <> 1 OR
   (SELECT COUNT(*) FROM dbo.Users WHERE UsernameNormalized=N'T04-FIXTURE-ADMIN' AND IsActive=1) <> 1
    THROW 51000, 'Fixture schema/admin mismatch.', 1;
DECLARE @store bigint=(SELECT Id FROM dbo.Stores), @code nvarchar(50)=N'$CaseCode';
DECLARE @product bigint=(SELECT Id FROM dbo.Products WHERE StoreId=@store AND Code=@code AND IsActive=1),
        @warehouse bigint=(SELECT Id FROM dbo.Warehouses WHERE StoreId=@store AND Code=@code AND IsActive=1),
        @customer bigint=(SELECT Id FROM dbo.Partners WHERE StoreId=@store AND Code=@code AND IsCustomer=1 AND IsActive=1),
        @cash bigint=(SELECT Id FROM dbo.CashAccounts WHERE StoreId=@store AND Code=@code AND Method=1 AND IsActive=1),
        @actor bigint=(SELECT Id FROM dbo.Users WHERE UsernameNormalized=N'T04-FIXTURE-ADMIN' AND IsActive=1),
        @today date=CONVERT(date,DATEADD(hour,7,SYSUTCDATETIME()));
IF @product IS NULL OR @warehouse IS NULL OR @customer IS NULL OR @cash IS NULL OR NOT EXISTS
   (SELECT 1 FROM dbo.Products p JOIN dbo.Units u ON u.Id=p.BaseUnitId WHERE p.Id=@product AND u.Code='CHAI')
    THROW 51001, 'Four active synthetic catalog objects with the same case code required.', 1;
IF (SELECT COUNT(*) FROM dbo.Documents WHERE StoreId=@store AND (PartnerId=@customer OR Note=@code)) > 1
    THROW 51002, 'More than one document for case; stop.', 1;
DECLARE @doc bigint=(SELECT Id FROM dbo.Documents WHERE StoreId=@store AND DocType=1 AND PartnerId=@customer AND Note=@code);
IF EXISTS(SELECT 1 FROM dbo.Documents WHERE StoreId=@store AND (PartnerId=@customer OR Note=@code) AND (@doc IS NULL OR Id<>@doc))
    THROW 51002, 'Unexpected document for case.', 1;
IF EXISTS(SELECT 1 FROM dbo.DocumentLines WHERE StoreId=@store AND (ProductId=@product OR WarehouseId=@warehouse) AND (@doc IS NULL OR DocumentId<>@doc))
    THROW 51002, 'Catalog objects already used on a different document.', 1;
IF EXISTS(SELECT 1 FROM dbo.Payments WHERE StoreId=@store AND CashAccountId=@cash AND (@doc IS NULL OR SourceDocumentId IS NULL OR SourceDocumentId<>@doc))
    THROW 51002, 'Cash account already used on another payment.', 1;
DECLARE @payment bigint=(SELECT Id FROM dbo.Payments WHERE StoreId=@store AND SourceDocumentId=@doc AND CashAccountId=@cash AND Purpose=5 AND Direction=1 AND PartnerId=@customer);
DECLARE @date date=COALESCE((SELECT BusinessDate FROM dbo.Documents WHERE Id=@doc),@today);
DECLARE @opening bigint=(
    SELECT b.Id FROM dbo.OpeningBatches b
    JOIN dbo.OpeningLines l ON l.BatchId=b.Id AND l.StoreId=b.StoreId
    JOIN dbo.StockMovements m ON m.OpeningLineId=l.Id AND m.StoreId=l.StoreId
    WHERE b.StoreId=@store AND b.Status=1 AND b.BusinessDate=@date
        AND l.Kind=1 AND l.ProductId=@product AND l.WarehouseId=@warehouse
        AND l.QuantityBase=20 AND l.ValueVnd=900000 AND m.QuantityDelta=20 AND m.ValueDelta=900000
);
IF @opening IS NULL OR NOT EXISTS (
    SELECT 1 FROM dbo.OpeningLines l JOIN dbo.CashMovements m ON m.OpeningLineId=l.Id AND m.StoreId=l.StoreId
    WHERE l.BatchId=@opening AND l.StoreId=@store AND l.Kind=4
        AND l.CashAccountId=@cash AND l.ValueVnd=1000000 AND m.AmountDelta=1000000
)
    THROW 51003, 'Posted opening with required TST-06 stock and cash not found.', 1;
SELECT CONCAT('metric:year=',YEAR(@date))
UNION ALL SELECT CONCAT('metric:businessDate=',CONVERT(char(10),@date,23))
UNION ALL SELECT CONCAT('metric:store=',@store)
UNION ALL SELECT CONCAT('metric:product=',@product)
UNION ALL SELECT CONCAT('metric:warehouse=',@warehouse)
UNION ALL SELECT CONCAT('metric:customer=',@customer)
UNION ALL SELECT CONCAT('metric:cash=',@cash)
UNION ALL SELECT CONCAT('metric:openingBatch=',@opening)
UNION ALL SELECT CONCAT('metric:stockQty=',COALESCE((SELECT QuantityBase FROM dbo.StockBalances WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockValue=',COALESCE((SELECT ValueVnd FROM dbo.StockBalances WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:ar=',COALESCE((SELECT SUM(OutstandingAmount) FROM dbo.DebtItems WHERE StoreId=@store AND PartnerId=@customer AND Direction=1),0))
UNION ALL SELECT CONCAT('metric:cashBalance=',COALESCE((SELECT BalanceVnd FROM dbo.CashBalances WHERE CashAccountId=@cash),0))
UNION ALL SELECT CONCAT('metric:stockLedgerQty=',COALESCE((SELECT SUM(QuantityDelta) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockLedgerValue=',COALESCE((SELECT SUM(ValueDelta) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockLedgerCount=',(SELECT COUNT(*) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse))
UNION ALL SELECT CONCAT('metric:arLedger=',COALESCE((SELECT SUM(m.AmountDelta) FROM dbo.DebtMovements m JOIN dbo.DebtItems d ON d.Id=m.DebtItemId AND d.StoreId=m.StoreId WHERE d.StoreId=@store AND d.PartnerId=@customer AND d.Direction=1),0))
UNION ALL SELECT CONCAT('metric:arLedgerCount=',(SELECT COUNT(*) FROM dbo.DebtMovements m JOIN dbo.DebtItems d ON d.Id=m.DebtItemId AND d.StoreId=m.StoreId WHERE d.StoreId=@store AND d.PartnerId=@customer AND d.Direction=1))
UNION ALL SELECT CONCAT('metric:cashLedger=',COALESCE((SELECT SUM(AmountDelta) FROM dbo.CashMovements WHERE StoreId=@store AND CashAccountId=@cash),0))
UNION ALL SELECT CONCAT('metric:cashLedgerCount=',(SELECT COUNT(*) FROM dbo.CashMovements WHERE StoreId=@store AND CashAccountId=@cash))
UNION ALL SELECT CONCAT('metric:docId=',COALESCE(@doc,0))
UNION ALL SELECT CONCAT('metric:docStatus=',COALESCE((SELECT Status FROM dbo.Documents WHERE Id=@doc),-1))
UNION ALL SELECT CONCAT('metric:docVersion=',COALESCE((SELECT CONVERT(varchar(18),CONVERT(binary(8),RowVersion),1) FROM dbo.Documents WHERE Id=@doc),'NONE'))
UNION ALL SELECT CONCAT('metric:docNumber=',COALESCE((SELECT Number FROM dbo.Documents WHERE Id=@doc),'NONE'))
UNION ALL SELECT CONCAT('metric:docTotalsMatch=',(SELECT COUNT(*) FROM dbo.Documents WHERE Id=@doc AND BusinessDate=@date AND Subtotal=240000 AND DiscountAmount=0 AND Total=240000 AND PaidAtPosting=180000))
UNION ALL SELECT CONCAT('metric:cost=',COALESCE((SELECT SUM(CostAmount) FROM dbo.DocumentLines WHERE DocumentId=@doc),0))
UNION ALL SELECT CONCAT('metric:costMatch=',(SELECT COUNT(*) FROM dbo.DocumentLines WHERE DocumentId=@doc AND CostAmount=180000 AND CostUnitSnapshot=45000))
UNION ALL SELECT CONCAT('metric:profitMatch=',(SELECT COUNT(*) FROM dbo.vw_SalesProfitMovements WHERE DocumentId=@doc AND NetRevenue=240000 AND CostOfGoodsSold=180000 AND NetRevenue-CostOfGoodsSold=60000))
UNION ALL SELECT CONCAT('metric:lineCount=',(SELECT COUNT(*) FROM dbo.DocumentLines WHERE DocumentId=@doc))
UNION ALL SELECT CONCAT('metric:lineMatches=',(SELECT COUNT(*) FROM dbo.DocumentLines WHERE DocumentId=@doc AND ProductId=@product AND WarehouseId=@warehouse AND QuantityEntered=4 AND FactorSnapshot=1 AND QuantityBase=4 AND UnitPrice=60000 AND GrossAmount=240000 AND AllocatedDiscount=0 AND NetAmount=240000 AND IsPromotion=0))
UNION ALL SELECT CONCAT('metric:paymentId=',COALESCE(@payment,0))
UNION ALL SELECT CONCAT('metric:paymentCount=',(SELECT COUNT(*) FROM dbo.Payments WHERE SourceDocumentId=@doc))
UNION ALL SELECT CONCAT('metric:paymentStatus=',COALESCE((SELECT Status FROM dbo.Payments WHERE Id=@payment),-1))
UNION ALL SELECT CONCAT('metric:paymentNumber=',COALESCE((SELECT Number FROM dbo.Payments WHERE Id=@payment),'NONE'))
UNION ALL SELECT CONCAT('metric:paymentAmount=',COALESCE((SELECT Amount FROM dbo.Payments WHERE Id=@payment),0))
UNION ALL SELECT CONCAT('metric:stockPosted=',(SELECT COUNT(*) FROM dbo.StockMovements m JOIN dbo.DocumentLines l ON l.Id=m.DocumentLineId AND l.StoreId=m.StoreId WHERE l.DocumentId=@doc AND m.ProductId=@product AND m.WarehouseId=@warehouse AND m.MovementType=3 AND m.QuantityDelta=-4 AND m.ValueDelta=-180000 AND m.CostUnitSnapshot=45000 AND m.UserId=@actor))
UNION ALL SELECT CONCAT('metric:arPosted=',(SELECT COUNT(*) FROM dbo.DebtItems WHERE SourceDocumentId=@doc AND PartnerId=@customer AND Direction=1 AND OriginalAmount=60000 AND OutstandingAmount=60000))
UNION ALL SELECT CONCAT('metric:arMovementPosted=',(SELECT COUNT(*) FROM dbo.DebtMovements WHERE SourceDocumentId=@doc AND MovementType=2 AND AmountDelta=60000 AND UserId=@actor))
UNION ALL SELECT CONCAT('metric:cashPosted=',(SELECT COUNT(*) FROM dbo.CashMovements WHERE PaymentId=@payment AND CashAccountId=@cash AND AmountDelta=180000 AND UserId=@actor))
UNION ALL SELECT CONCAT('metric:allocations=',(SELECT COUNT(*) FROM dbo.PaymentAllocations WHERE PaymentId=@payment))
UNION ALL SELECT CONCAT('metric:actorMatch=',(SELECT COUNT(*) FROM dbo.Documents WHERE Id=@doc AND PostedBy=@actor AND PostedAtUtc IS NOT NULL))
UNION ALL SELECT CONCAT('metric:paymentActorMatch=',(SELECT COUNT(*) FROM dbo.Payments WHERE Id=@payment AND PostedByUserId=@actor AND PostedAtUtc IS NOT NULL))
UNION ALL SELECT CONCAT('metric:auditPosted=',(SELECT COUNT(*) FROM dbo.AuditLogs WHERE StoreId=@store AND EntityType='Document' AND EntityId=@doc AND [Action]='SalePosted'))
UNION ALL SELECT CONCAT('metric:auditActorMatch=',(SELECT COUNT(*) FROM dbo.AuditLogs WHERE StoreId=@store AND EntityType='Document' AND EntityId=@doc AND [Action]='SalePosted' AND UserId=@actor AND CorrelationId<>'00000000-0000-0000-0000-000000000000'))
UNION ALL SELECT CONCAT('metric:idempotencyCount=',(SELECT COUNT(*) FROM dbo.IdempotencyRequests WHERE StoreId=@store AND Operation='sale-post' AND ResultRef=CONVERT(nvarchar(30),@doc)))
UNION ALL SELECT CONCAT('metric:idempotencyMatch=',(SELECT COUNT(*) FROM dbo.IdempotencyRequests WHERE StoreId=@store AND UserId=@actor AND Operation='sale-post' AND ResultRef=CONVERT(nvarchar(30),@doc) AND StatusCode=200 AND TRY_CONVERT(bigint,JSON_VALUE(ResultJson,'$.id'))=@doc))
UNION ALL SELECT CONCAT('metric:counter_',DocType,'_',BusinessYear,'=',NextNumber) FROM dbo.DocumentCounters WHERE StoreId=@store;
"@
$rows = & sqlcmd -S 'tcp:TUAN-VI\MSI' -d $Database -E -N -b -l 5 -h -1 -W -w 65535 -Q $sql
if ($LASTEXITCODE -ne 0) { throw 'Read-only TLS/fixture/query failed. No evidence created.' }
$m = [ordered]@{}
foreach ($row in $rows) {
    if ($row -match '^metric:([A-Za-z0-9_]+)=(.+?)\s*$') {
        if ($m.Contains($Matches[1])) { throw 'Duplicate metric.' }
        $m[$Matches[1]] = $Matches[2]
    }
}
$errors = [Collections.Generic.List[string]]::new()
function Expect([string]$key, [object]$expected) {
    if (-not $m.Contains($key)) { $errors.Add("Missing $key"); return }
    $actual = $m[$key]
    if ($expected -is [string]) { $pass = $actual -ceq $expected }
    else { $pass = [decimal]::Parse($actual,[Globalization.CultureInfo]::InvariantCulture) -eq [decimal]$expected }
    if (-not $pass) { $errors.Add("$key expected $expected, actual $actual") }
}
if (-not $m.Contains('year')) { throw 'No SQL snapshot rows.' }
$year = $m['year']; $bh = "counter_1_$year"; $pt = "counter_5_$year"
foreach ($key in @($bh,$pt)) { if (-not $m.Contains($key)) { $m[$key]='1' } }
$posted = $Stage -in @('posted','lookup','recovered')
$before = $Stage -eq 'before'
$qty = if ($posted) {16} else {20}; $value = if ($posted) {720000} else {900000}
$ar = if ($posted) {60000} else {0}; $cashBalance = if ($posted) {1180000} else {1000000}
$count = if ($posted) {2} else {1}; $one = if ($posted) {1} else {0}
$expected = @{stockQty=$qty;stockValue=$value;ar=$ar;cashBalance=$cashBalance;stockLedgerQty=$qty;stockLedgerValue=$value;stockLedgerCount=$count;arLedger=$ar;arLedgerCount=$one;cashLedger=$cashBalance;cashLedgerCount=$count;stockPosted=$one;arPosted=$one;arMovementPosted=$one;cashPosted=$one;allocations=0;actorMatch=$one;paymentActorMatch=$one;auditPosted=$one;auditActorMatch=$one;idempotencyCount=$one;idempotencyMatch=$one}
$expected.cost = 180000 * $one
$expected.costMatch = $one
$expected.profitMatch = $one
foreach ($key in $expected.Keys) { Expect $key $expected[$key] }
if ($before) {
    foreach ($key in @('docId','paymentId','docTotalsMatch','lineCount','lineMatches','paymentCount','paymentAmount')) { Expect $key 0 }
    Expect docStatus -1; Expect paymentStatus -1; Expect docNumber 'NONE'; Expect paymentNumber 'NONE'
    Expect docVersion 'NONE'
} else {
    foreach ($key in @('docTotalsMatch','lineCount','lineMatches','paymentCount')) { Expect $key 1 }
    if ([long]$m.docId -le 0 -or [long]$m.paymentId -le 0) { $errors.Add('Missing document or payment ID') }
    if ($m.docVersion -cnotmatch '\A0x[0-9A-Fa-f]{16}\z') { $errors.Add('Missing or invalid document rowversion.') }
    Expect paymentAmount 180000; Expect docStatus $one; Expect paymentStatus $one
    if (-not $posted) { Expect docNumber 'NONE'; Expect paymentNumber 'NONE' }
}
if ($previous) {
    foreach ($key in @('year','businessDate','store','product','warehouse','customer','cash','openingBatch')) {
        Expect $key ([string]$previous.metrics[$key])
    }
    if ($Stage -ne 'draft') { Expect docId ([string]$previous.metrics.docId); Expect paymentId ([string]$previous.metrics.paymentId) }
    $counterKeys = @($previous.metrics.Keys + $m.Keys | Where-Object { $_ -like 'counter_*' } | Sort-Object -Unique)
    foreach ($key in $counterKeys) {
        if (-not $previous.metrics.Contains($key) -or -not $m.Contains($key)) { $errors.Add("Unexpected counter set change: $key"); continue }
        $next = [long]$previous.metrics[$key]
        if ($Stage -eq 'posted' -and $key -in @($bh,$pt)) { $next++ }
        Expect $key $next
    }
    if ($Stage -eq 'posted') {
        if ($previous.metrics.docVersion -cnotmatch '\A0x[0-9A-Fa-f]{16}\z') {
            $errors.Add('Missing or invalid draft rowversion in the previous snapshot.')
        } elseif ($m.docVersion -eq $previous.metrics.docVersion) {
            $errors.Add('Posting did not change rowversion.')
        }
        Expect docNumber ('BH-{0}-{1:D6}' -f $year,[long]$previous.metrics[$bh])
        Expect paymentNumber ('PT-{0}-{1:D6}' -f $year,[long]$previous.metrics[$pt])
    } elseif ($Stage -in @('lookup','recovered')) {
        foreach ($key in $previous.metrics.Keys) { Expect $key ([string]$previous.metrics[$key]) }
    }
}
$result = [ordered]@{database=$Database;caseCode=$CaseCode;stage=$Stage;source='Read-only SQL Server TCP/TLS';capturedAt=(Get-Date).ToString('o');passed=($errors.Count -eq 0);metrics=$m;errors=@($errors.ToArray())}
# Preserve failures as independent evidence; never overwrite any stage file.
$json = $result | ConvertTo-Json -Depth 6
$stream = [IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
try { $writer = [IO.StreamWriter]::new($stream,[Text.UTF8Encoding]::new($false)); try { $writer.WriteLine($json) } finally { $writer.Dispose() } } finally { $stream.Dispose() }
if ($errors.Count) { throw "FAIL: $($errors -join '; '). Evidence: $path" }
Write-Host "PASS $Stage : $path"
