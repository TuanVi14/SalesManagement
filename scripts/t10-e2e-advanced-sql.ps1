function Save-T10AdvancedSnapshot($Context,$Seed,[ValidatePattern('\A[a-zA-Z0-9-]+\z')][string]$Stage,[long]$DraftId = 0) {
    $database = $Context.Database
    if ($database -cnotmatch '\ASalesManagement_T04_T10_[0-9]{17}\z') { throw 'Unexpected advanced QA database.' }
    $source = [long]$Seed.OriginId
    $product = [long]$Seed.ProductId
    $warehouse = [long]$Seed.WarehouseId
    $cash = [long]$Seed.CashAccountId
    if ($source -le 0 -or $product -le 0 -or $warehouse -le 0 -or $cash -le 0 -or $DraftId -lt 0) {
        throw 'Advanced SQL IDs must come from the synthetic QA fixture.'
    }
    $sql = @"
SET NOCOUNT ON;
IF DB_NAME() <> '$database' OR UPPER(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI'
 OR NOT EXISTS (SELECT 1 FROM sys.dm_exec_connections WHERE session_id=@@SPID AND net_transport='TCP' AND encrypt_option='TRUE')
 OR (SELECT COUNT(*) FROM dbo.Stores) <> 1
 THROW 51000, 'Unexpected QA SQL/TLS identity', 1;
SET TRANSACTION ISOLATION LEVEL SERIALIZABLE;
BEGIN TRANSACTION;
DECLARE @store bigint=(SELECT Id FROM dbo.Stores), @source bigint=$source, @document bigint=$DraftId,
 @product bigint=$product, @warehouse bigint=$warehouse, @cash bigint=$cash;
IF NOT EXISTS (SELECT 1 FROM dbo.Documents WHERE StoreId=@store AND Id=@source AND Status=1)
 OR (@document<>0 AND NOT EXISTS (SELECT 1 FROM dbo.Documents WHERE StoreId=@store AND Id=@document AND OriginalDocumentId=@source))
 THROW 51001, 'Unexpected advanced QA documents', 1;
SELECT CONCAT('metric:sourceVersion=',(SELECT CONVERT(varchar(18),CONVERT(binary(8),RowVersion),1) FROM dbo.Documents WHERE Id=@source AND StoreId=@store))
UNION ALL SELECT CONCAT('metric:stockQty=',COALESCE((SELECT QuantityBase FROM dbo.StockBalances WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockValue=',COALESCE((SELECT ValueVnd FROM dbo.StockBalances WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockLedgerQty=',COALESCE((SELECT SUM(QuantityDelta) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockLedgerValue=',COALESCE((SELECT SUM(ValueDelta) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse),0))
UNION ALL SELECT CONCAT('metric:stockCount=',(SELECT COUNT(*) FROM dbo.StockMovements WHERE StoreId=@store AND ProductId=@product AND WarehouseId=@warehouse))
UNION ALL SELECT CONCAT('metric:debt=',COALESCE((SELECT SUM(OutstandingAmount) FROM dbo.DebtItems WHERE StoreId=@store AND SourceDocumentId=@source),0))
UNION ALL SELECT CONCAT('metric:debtLedger=',COALESCE((SELECT SUM(m.AmountDelta) FROM dbo.DebtMovements m JOIN dbo.DebtItems d ON m.DebtItemId=d.Id AND m.StoreId=d.StoreId WHERE d.StoreId=@store AND d.SourceDocumentId=@source),0))
UNION ALL SELECT CONCAT('metric:debtCount=',(SELECT COUNT(*) FROM dbo.DebtMovements m JOIN dbo.DebtItems d ON m.DebtItemId=d.Id AND m.StoreId=d.StoreId WHERE d.StoreId=@store AND d.SourceDocumentId=@source))
UNION ALL SELECT CONCAT('metric:cash=',COALESCE((SELECT BalanceVnd FROM dbo.CashBalances WHERE CashAccountId=@cash),0))
UNION ALL SELECT CONCAT('metric:cashLedger=',COALESCE((SELECT SUM(AmountDelta) FROM dbo.CashMovements WHERE StoreId=@store AND CashAccountId=@cash),0))
UNION ALL SELECT CONCAT('metric:cashCount=',(SELECT COUNT(*) FROM dbo.CashMovements WHERE StoreId=@store AND CashAccountId=@cash))
UNION ALL SELECT CONCAT('metric:returnCount=',(SELECT COUNT(*) FROM dbo.Documents WHERE StoreId=@store AND OriginalDocumentId=@source))
UNION ALL SELECT CONCAT('metric:postedReturnCount=',(SELECT COUNT(*) FROM dbo.Documents WHERE StoreId=@store AND OriginalDocumentId=@source AND Status=1))
UNION ALL SELECT CONCAT('metric:doc=',@document)
UNION ALL SELECT CONCAT('metric:docStatus=',COALESCE((SELECT Status FROM dbo.Documents WHERE StoreId=@store AND Id=@document),-1))
UNION ALL SELECT CONCAT('metric:docVersion=',COALESCE((SELECT CONVERT(varchar(18),CONVERT(binary(8),RowVersion),1) FROM dbo.Documents WHERE StoreId=@store AND Id=@document),'NONE'))
UNION ALL SELECT CONCAT('metric:docNumber=',COALESCE((SELECT Number FROM dbo.Documents WHERE StoreId=@store AND Id=@document),'NONE'))
UNION ALL SELECT CONCAT('metric:docTotal=',COALESCE((SELECT Total FROM dbo.Documents WHERE StoreId=@store AND Id=@document),0))
UNION ALL SELECT CONCAT('metric:docCash=',COALESCE((SELECT PaidAtPosting FROM dbo.Documents WHERE StoreId=@store AND Id=@document),0))
UNION ALL SELECT CONCAT('metric:docPostedBy=',COALESCE((SELECT PostedBy FROM dbo.Documents WHERE StoreId=@store AND Id=@document),0))
UNION ALL SELECT CONCAT('metric:docCost=',COALESCE((SELECT SUM(CostAmount) FROM dbo.DocumentLines WHERE StoreId=@store AND DocumentId=@document),0))
UNION ALL SELECT CONCAT('metric:docQty=',COALESCE((SELECT SUM(QuantityBase) FROM dbo.DocumentLines WHERE StoreId=@store AND DocumentId=@document),0))
UNION ALL SELECT CONCAT('metric:paymentCount=',(SELECT COUNT(*) FROM dbo.Payments WHERE StoreId=@store AND SourceDocumentId=@document))
UNION ALL SELECT CONCAT('metric:docAuditCount=',(SELECT COUNT(*) FROM dbo.AuditLogs WHERE StoreId=@store AND EntityType='Document' AND EntityId=@document))
UNION ALL SELECT CONCAT('metric:returnPostKeys=',(SELECT COUNT(*) FROM dbo.IdempotencyRequests WHERE StoreId=@store AND Operation='return.post'))
UNION ALL SELECT CONCAT('metric:docPostKeys=',(SELECT COUNT(*) FROM dbo.IdempotencyRequests WHERE StoreId=@store AND Operation='return.post' AND ResultRef=CONVERT(nvarchar(30),@document)))
UNION ALL SELECT CONCAT('metric:counter_',DocType,'_',BusinessYear,'=',NextNumber) FROM dbo.DocumentCounters WHERE StoreId=@store;
COMMIT;
"@
    $lines = & sqlcmd -S 'tcp:TUAN-VI\MSI' -d $database -E -N -b -l 5 -t 20 -h -1 -W -Q $sql
    if ($LASTEXITCODE -ne 0) { throw 'Advanced read-only SQL snapshot failed.' }
    $metrics = [ordered]@{}
    foreach ($line in $lines) {
        if ($line -match '^metric:([a-zA-Z0-9_]+)=(.+?)\s*$') {
            if ($metrics.Contains($Matches[1])) { throw 'Duplicate advanced SQL metric.' }
            $metrics[$Matches[1]] = $Matches[2]
        }
    }
    if ($metrics.sourceVersion -notmatch '^0x[0-9a-fA-F]{16}$' -or $metrics.Count -lt 20) { throw 'Incomplete advanced SQL snapshot.' }
    $path = Join-Path $Context.EvidenceFolder "sql-$Stage.json"
    $json = @{ database=$database; stage=$Stage; capturedAt=[datetime]::UtcNow; source='Read-only SQL Server TCP/TLS'
        originId=$source; draftId=$DraftId; metrics=$metrics } | ConvertTo-Json -Depth 5
    $stream = [IO.File]::Open($path,[IO.FileMode]::CreateNew,[IO.FileAccess]::Write)
    try {
        $bytes = [Text.UTF8Encoding]::new($false).GetBytes($json)
        $stream.Write($bytes)
    } finally { $stream.Dispose() }
    $metrics
}

function Assert-T10AdvancedSnapshotEqual($Before,$After) {
    $oldLines = @($Before.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" })
    $newLines = @($After.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" })
    if (@(Compare-Object $oldLines $newLines).Count) { throw 'Read-only SQL snapshots differ.' }
}
