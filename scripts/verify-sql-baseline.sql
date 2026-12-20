-- Run against a fresh SalesManagement_T03_ database initialized from the baseline.
-- Fixture data and rehearsal DDL are rolled back in the same transaction.

SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;
SET XACT_ABORT OFF;
IF DB_NAME() NOT LIKE N'SalesManagement[_]T03[_]%'
    THROW 51002, N'Unexpected test database.', 1;

IF (SELECT COUNT(*) FROM sys.tables WHERE is_ms_shipped=0) <> 35
  OR (SELECT COUNT(*) FROM sys.views WHERE is_ms_shipped=0) <> 5
  OR (SELECT COUNT(*) FROM dbo.Roles) <> 3
  OR (SELECT COUNT(*) FROM dbo.Permissions) <> 21
  OR (SELECT COUNT(*) FROM dbo.RolePermissions) <> 31
  OR (SELECT COUNT(*) FROM dbo.Units) <> 15
  OR EXISTS (SELECT 1 FROM dbo.Users)
    THROW 51003, N'Unexpected bootstrap seed.', 1;
PRINT 'PASS bootstrap seed and object counts';

BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @userId bigint, @storeId bigint, @unitId bigint,
        @warehouseId bigint, @productId bigint, @partnerId bigint,
        @accountId bigint, @batchId bigint, @stockLineId bigint,
        @debtLineId bigint, @cashLineId bigint, @debtItemId bigint,
        @key uniqueidentifier = NEWID(), @day date = '20261220';

    INSERT dbo.Users(UsernameNormalized, DisplayName, PasswordHash, IsActive)
        VALUES (N'T03_FIXTURE', N'Disabled fixture', N'fixture-disabled', 0);
    SET @userId = SCOPE_IDENTITY();
    INSERT dbo.Stores(Name) VALUES (N'T03 fixture');
    SET @storeId = SCOPE_IDENTITY();
    SELECT @unitId = Id FROM dbo.Units WHERE Code = N'CAI';
    INSERT dbo.Warehouses(StoreId, Code, Name) VALUES (@storeId, N'T03_K', N'T03 warehouse');
    SET @warehouseId = SCOPE_IDENTITY();
    INSERT dbo.Products(StoreId, Code, Name, BaseUnitId) VALUES (@storeId, N'T03_SP', N'T03 product', @unitId);
    SET @productId = SCOPE_IDENTITY();
    INSERT dbo.Partners(StoreId, Code, FullName, IsCustomer, IsSupplier)
        VALUES (@storeId, N'T03_KH', N'T03 partner', 1, 0);
    SET @partnerId = SCOPE_IDENTITY();
    INSERT dbo.CashAccounts(StoreId, Code, Name, Method) VALUES (@storeId, N'T03_Q', N'T03 cash', 1);
    SET @accountId = SCOPE_IDENTITY();

    INSERT dbo.DocumentCounters(StoreId, DocType, BusinessYear) VALUES (@storeId, 8, 2026);
    IF NOT EXISTS (SELECT 1 FROM dbo.DocumentCounters WHERE StoreId=@storeId AND DocType=8 AND BusinessYear=2026 AND NextNumber=1)
        THROW 51004, N'Unexpected document counter default.', 1;

    INSERT dbo.OpeningBatches(StoreId, BusinessDate, Number, Status, CreatedByUserId, PostedByUserId, PostedAtUtc)
        VALUES (@storeId, @day, N'T03-000001', 1, @userId, @userId, SYSUTCDATETIME());
    SET @batchId = SCOPE_IDENTITY();

    INSERT dbo.OpeningLines(StoreId, BatchId, Kind, ProductId, WarehouseId, QuantityBase, ValueVnd)
        VALUES (@storeId, @batchId, 1, @productId, @warehouseId, 10, 400000);
    SET @stockLineId = SCOPE_IDENTITY();
    INSERT dbo.OpeningLines(StoreId, BatchId, Kind, PartnerId, ValueVnd)
        VALUES (@storeId, @batchId, 2, @partnerId, 250000);
    SET @debtLineId = SCOPE_IDENTITY();
    INSERT dbo.OpeningLines(StoreId, BatchId, Kind, CashAccountId, ValueVnd)
        VALUES (@storeId, @batchId, 4, @accountId, 1000000);
    SET @cashLineId = SCOPE_IDENTITY();

    INSERT dbo.StockBalances(StoreId, WarehouseId, ProductId, QuantityBase, ValueVnd)
        VALUES (@storeId, @warehouseId, @productId, 10, 400000);
    INSERT dbo.StockMovements(StoreId, WarehouseId, ProductId, BusinessDate, OpeningLineId, MovementType, QuantityDelta, ValueDelta, UserId)
        VALUES (@storeId, @warehouseId, @productId, @day, @stockLineId, 1, 10, 400000, @userId);

    INSERT dbo.DebtItems(StoreId, PartnerId, Direction, SourceOpeningLineId, IssueDate, OriginalAmount, OutstandingAmount)
        VALUES (@storeId, @partnerId, 1, @debtLineId, @day, 250000, 250000);
    SET @debtItemId = SCOPE_IDENTITY();
    INSERT dbo.DebtMovements(StoreId, DebtItemId, BusinessDate, AmountDelta, SourceOpeningLineId, MovementType, UserId)
        VALUES (@storeId, @debtItemId, @day, 250000, @debtLineId, 1, @userId);

    INSERT dbo.CashBalances(CashAccountId, BalanceVnd) VALUES (@accountId, 1000000);
    INSERT dbo.CashMovements(StoreId, CashAccountId, BusinessDate, AmountDelta, OpeningLineId, UserId)
        VALUES (@storeId, @accountId, @day, 1000000, @cashLineId, @userId);

    IF NOT EXISTS (SELECT 1 FROM dbo.vw_StockReconciliation WHERE StoreId=@storeId AND ProductId=@productId AND LedgerQuantity=10 AND LedgerValue=400000 AND QuantityDifference=0 AND ValueDifference=0)
      OR NOT EXISTS (SELECT 1 FROM dbo.vw_DebtReconciliation WHERE DebtItemId=@debtItemId AND LedgerAmount=250000 AND Difference=0)
      OR NOT EXISTS (SELECT 1 FROM dbo.vw_CashReconciliation WHERE CashAccountId=@accountId AND LedgerAmount=1000000 AND Difference=0)
        THROW 51005, N'Ledger and projection do not reconcile.', 1;
    PRINT 'PASS stock, receivables and cash reconciliation';

    BEGIN TRY
        UPDATE dbo.StockBalances SET QuantityBase=-1 WHERE StoreId=@storeId AND ProductId=@productId;
        THROW 51006, N'Negative stock was accepted.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() <> 547 OR ERROR_MESSAGE() NOT LIKE '%CK_StockBalances_Values%' THROW;
    END CATCH;

    INSERT dbo.IdempotencyRequests(StoreId, UserId, Operation, [Key], RequestHash, StatusCode)
        VALUES (@storeId, @userId, 'T03_OpeningPost', @key, 'fixture-only', 200);
    BEGIN TRY
        INSERT dbo.IdempotencyRequests(StoreId, UserId, Operation, [Key], RequestHash, StatusCode)
            VALUES (@storeId, @userId, 'T03_OpeningPost', @key, 'fixture-duplicate', 200);
        THROW 51007, N'Duplicate idempotency key was accepted.', 1;
    END TRY
    BEGIN CATCH
        IF ERROR_NUMBER() NOT IN (2601, 2627) OR ERROR_MESSAGE() NOT LIKE '%PK_IdempotencyRequests%' THROW;
    END CATCH;
    PRINT 'PASS stock CHECK, document counter default and duplicate idempotency key';

    DECLARE @stockVersion binary(8);
    SELECT @stockVersion=RowVersion FROM dbo.StockBalances
        WHERE StoreId=@storeId AND WarehouseId=@warehouseId AND ProductId=@productId;
    UPDATE dbo.StockBalances SET LastBusinessDate=@day
        WHERE StoreId=@storeId AND WarehouseId=@warehouseId AND ProductId=@productId;
    IF NOT EXISTS (
        SELECT 1 FROM dbo.StockBalances
        WHERE StoreId=@storeId AND WarehouseId=@warehouseId AND ProductId=@productId AND RowVersion<>@stockVersion
    )
        THROW 51010, N'Stock balance rowversion did not change.', 1;
    PRINT 'PASS stock balance rowversion';

    ALTER TABLE dbo.Stores ADD T03MigrationMarker bit NULL;
    EXEC sys.sp_executesql
        N'UPDATE dbo.Stores SET T03MigrationMarker=1 WHERE Id=@id;
          IF NOT EXISTS (SELECT 1 FROM dbo.Stores WHERE Id=@id AND T03MigrationMarker=1)
              THROW 51008, N''DDL rehearsal failed.'', 1;',
        N'@id bigint', @id=@storeId;
    ROLLBACK TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

IF COL_LENGTH(N'dbo.Stores', N'T03MigrationMarker') IS NOT NULL
    OR EXISTS (SELECT 1 FROM dbo.Users WHERE UsernameNormalized=N'T03_FIXTURE')
    OR EXISTS (SELECT 1 FROM dbo.Stores WHERE Name=N'T03 fixture')
    OR EXISTS (SELECT 1 FROM dbo.StockMovements)
    OR EXISTS (SELECT 1 FROM dbo.DebtMovements)
    OR EXISTS (SELECT 1 FROM dbo.CashMovements)
    OR EXISTS (SELECT 1 FROM dbo.IdempotencyRequests)
    OR (SELECT COUNT(*) FROM dbo.Units) <> 15
    THROW 51009, N'Transaction rollback rehearsal left unexpected changes.', 1;
PRINT 'PASS rollback of fixture and rehearsal DDL, seed retained';
