/*
    SalesManagement — SQL Server 2022 / 2025, schema MVP v0.1.1
    19/12/2026 | Sửa cú pháp tên cột; Theo DATABASE.md, BUSINESS_RULES.md và ARCHITECTURE.md.

    Cách dùng: mở trong SQL Server Management Studio (SSMS), kết nối instance
    thử nghiệm và Execute toàn bộ script. Tạo database SalesManagement nếu chưa có.
    Nếu database đã có bảng người dùng, script từ chối tạo schema để bảo toàn dữ liệu.
    Không DROP, TRUNCATE, DELETE dữ liệu hiện có. Cần quyền CREATE DATABASE/DDL.
    Không chạy song song với EF Core initial migration trên cùng database.
    Codex cần đồng bộ mapping và migration EF Core trước khi dùng production.
    Script tạo cấu trúc và seed role/permission/đơn vị, KHÔNG tạo mật khẩu admin.

    Mã enum (smallint):
    DocumentType: 1 Sale, 2 Purchase, 3 SaleReturn, 4 PurchaseReturn,
                  5 Receipt, 6 Expense, 7 InventoryCount, 8 Opening.
    Status: 0 Draft, 1 Posted, 2 Cancelled (nháp), 3 Voided.
    DebtDirection: 1 AR, 2 AP.
    CashDirection: 1 In, 2 Out; CashMethod: 1 Cash, 2 BankTransfer.
    PaymentPurpose: 1 SettleAR, 2 SettleAP, 3 OtherIncome, 4 OtherExpense,
                    5 SaleReceipt, 6 PurchasePayment, 7 SaleRefund, 8 PurchaseRefund.
    OpeningKind: 1 Stock, 2 AR, 3 AP, 4 Cash.
    StockMovementType: 1 Opening, 2 Purchase, 3 Sale, 4 SaleReturn,
                       5 PurchaseReturn, 6 CountAdjustment, 7 Reversal.
    DebtMovementType: 1 Opening, 2 Invoice, 3 Payment, 4 Return, 5 Reversal.
    ImportKind: 1 Products, 2 Partners, 3 StockOpening, 4 AROpening,
                5 APOpening, 6 CashOpening.
    ImportStatus: 0 Preview, 1 Validated, 2 Committed, 3 Rejected.
    BackupStatus: 0 Running, 1 Succeeded, 2 Failed.
    Điều kiện liên bảng/số dư, phân quyền, giá vốn, audit bất biến và idempotency
    phải được thực thi ở API trong transaction theo tài liệu nghiệp vụ.
*/
USE [master];
GO
IF DB_ID(N'SalesManagement') IS NULL
    EXEC(N'CREATE DATABASE [SalesManagement]');
GO
USE [SalesManagement];
GO
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET ARITHABORT ON;
SET NUMERIC_ROUNDABORT OFF;

BEGIN TRY
    BEGIN TRANSACTION;
    IF DB_NAME() <> N'SalesManagement'
        THROW 50000, N'Phải chạy trong database SalesManagement.', 1;
    IF EXISTS (SELECT 1 FROM sys.tables WHERE is_ms_shipped = 0)
        THROW 50001, N'Database đã có bảng. Dừng để tránh ghi đè; hãy dùng database thử nghiệm trống hoặc migration.', 1;

    -- 01. Danh tính, phân quyền và phiên đăng nhập
    CREATE TABLE dbo.Users (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Users PRIMARY KEY,
        UsernameNormalized nvarchar(100) NOT NULL CONSTRAINT UQ_Users_Username UNIQUE,
        DisplayName nvarchar(250) NOT NULL,
        PasswordHash nvarchar(512) NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_Users_IsActive DEFAULT 1,
        MustChangePassword bit NOT NULL CONSTRAINT DF_Users_MustChange DEFAULT 1,
        SecurityVersion int NOT NULL CONSTRAINT DF_Users_SecurityVersion DEFAULT 1,
        FailedLoginCount int NOT NULL CONSTRAINT DF_Users_FailedLogin DEFAULT 0,
        LockoutEndUtc datetime2(3) NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Users_Created DEFAULT SYSUTCDATETIME(),
        UpdatedAtUtc datetime2(3) NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT CK_Users_Username CHECK (LEN(TRIM(UsernameNormalized)) > 0 AND SecurityVersion >= 1 AND FailedLoginCount >= 0),
        CONSTRAINT CK_Users_Hash CHECK (LEN(PasswordHash)>0)
    );
    CREATE TABLE dbo.Roles (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Roles PRIMARY KEY,
        Code nvarchar(50) NOT NULL CONSTRAINT UQ_Roles_Code UNIQUE,
        Name nvarchar(250) NOT NULL
    );
    CREATE TABLE dbo.Permissions (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Permissions PRIMARY KEY,
        Code nvarchar(50) NOT NULL CONSTRAINT UQ_Permissions_Code UNIQUE,
        Name nvarchar(250) NOT NULL
    );
    CREATE TABLE dbo.UserRoles (
        UserId bigint NOT NULL REFERENCES dbo.Users(Id),
        RoleId bigint NOT NULL REFERENCES dbo.Roles(Id),
        CONSTRAINT PK_UserRoles PRIMARY KEY (UserId, RoleId)
    );
    CREATE TABLE dbo.RolePermissions (
        RoleId bigint NOT NULL REFERENCES dbo.Roles(Id),
        PermissionId bigint NOT NULL REFERENCES dbo.Permissions(Id),
        CONSTRAINT PK_RolePermissions PRIMARY KEY (RoleId, PermissionId)
    );
    CREATE TABLE dbo.AuthSessions (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuthSessions PRIMARY KEY,
        UserId bigint NOT NULL REFERENCES dbo.Users(Id),
        RefreshTokenHash varchar(128) NOT NULL CONSTRAINT UQ_AuthSessions_Hash UNIQUE,
        ExpiresAtUtc datetime2(3) NOT NULL,
        RevokedAtUtc datetime2(3) NULL,
        SecurityVersion int NOT NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_AuthSessions_Created DEFAULT SYSUTCDATETIME(),
        CONSTRAINT CK_AuthSessions_Expiry CHECK (ExpiresAtUtc > CreatedAtUtc AND SecurityVersion >= 1),
        CONSTRAINT CK_AuthSessions_Revocation CHECK (RevokedAtUtc IS NULL OR RevokedAtUtc >= CreatedAtUtc)
    );
    CREATE INDEX IX_AuthSessions_User ON dbo.AuthSessions(UserId, ExpiresAtUtc);

    -- 02. Cửa hàng và danh mục
    CREATE TABLE dbo.Stores (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Stores PRIMARY KEY,
        Name nvarchar(250) NOT NULL,
        Address nvarchar(500) NULL,
        Phone nvarchar(30) NULL,
        Currency char(3) NOT NULL CONSTRAINT DF_Stores_Currency DEFAULT 'VND',
        TimeZone nvarchar(100) NOT NULL CONSTRAINT DF_Stores_TimeZone DEFAULT N'SE Asia Standard Time',
        DefaultWarehouseId bigint NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Stores_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL,
        CONSTRAINT CK_Stores_Currency CHECK (Currency = 'VND')
    );
    CREATE TABLE dbo.Warehouses (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Warehouses PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        Code nvarchar(50) NOT NULL,
        Name nvarchar(250) NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_Warehouses_IsActive DEFAULT 1,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Warehouses_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_Warehouses_StoreCode UNIQUE(StoreId,Code),
        CONSTRAINT UQ_Warehouses_StoreId UNIQUE(StoreId,Id)
    );
    ALTER TABLE dbo.Stores ADD CONSTRAINT FK_Stores_DefaultWarehouse
        FOREIGN KEY(Id,DefaultWarehouseId) REFERENCES dbo.Warehouses(StoreId,Id);
    CREATE TABLE dbo.ProductGroups (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProductGroups PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        Code nvarchar(50) NOT NULL,
        Name nvarchar(250) NOT NULL,
        ParentId bigint NULL,
        IsActive bit NOT NULL CONSTRAINT DF_ProductGroups_IsActive DEFAULT 1,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_ProductGroups_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_ProductGroups_StoreCode UNIQUE(StoreId,Code),
        CONSTRAINT UQ_ProductGroups_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT CK_ProductGroups_NotSelf CHECK (ParentId IS NULL OR ParentId <> Id),
        CONSTRAINT FK_ProductGroups_Parent FOREIGN KEY(StoreId,ParentId) REFERENCES dbo.ProductGroups(StoreId,Id)
    );
    CREATE TABLE dbo.Units (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Units PRIMARY KEY,
        Code nvarchar(50) NOT NULL CONSTRAINT UQ_Units_Code UNIQUE,
        Name nvarchar(250) NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_Units_IsActive DEFAULT 1,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Units_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL
    );
    CREATE TABLE dbo.Products (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Products PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        Code nvarchar(50) NOT NULL,
        Name nvarchar(250) NOT NULL,
        GroupId bigint NULL,
        [Type] nvarchar(100) NULL,
        BaseUnitId bigint NOT NULL REFERENCES dbo.Units(Id),
        DefaultSalePrice decimal(19,6) NOT NULL CONSTRAINT DF_Products_Price DEFAULT 0,
        LastPurchasePrice decimal(19,6) NULL,
        MinStockBase decimal(19,6) NOT NULL CONSTRAINT DF_Products_MinStock DEFAULT 0,
        IsActive bit NOT NULL CONSTRAINT DF_Products_IsActive DEFAULT 1,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Products_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_Products_StoreCode UNIQUE(StoreId,Code),
        CONSTRAINT UQ_Products_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_Products_Group FOREIGN KEY(StoreId,GroupId) REFERENCES dbo.ProductGroups(StoreId,Id),
        CONSTRAINT CK_Products_Prices CHECK (DefaultSalePrice>=0 AND (LastPurchasePrice IS NULL OR LastPurchasePrice>=0) AND MinStockBase>=0)
    );
    CREATE TABLE dbo.ProductUnits (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ProductUnits PRIMARY KEY,
        StoreId bigint NOT NULL,
        ProductId bigint NOT NULL,
        UnitId bigint NOT NULL REFERENCES dbo.Units(Id),
        FactorToBase decimal(19,6) NOT NULL,
        Barcode nvarchar(100) NULL,
        IsActive bit NOT NULL CONSTRAINT DF_ProductUnits_IsActive DEFAULT 1,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_ProductUnits_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_ProductUnits_ProductUnit UNIQUE(ProductId,UnitId),
        CONSTRAINT FK_ProductUnits_Product FOREIGN KEY(StoreId,ProductId) REFERENCES dbo.Products(StoreId,Id),
        CONSTRAINT CK_ProductUnits_Factor CHECK (FactorToBase>0),
        CONSTRAINT CK_ProductUnits_Barcode CHECK (Barcode IS NULL OR LEN(TRIM(Barcode))>0)
    );
    CREATE UNIQUE INDEX UX_ProductUnits_StoreBarcode ON dbo.ProductUnits(StoreId,Barcode) WHERE Barcode IS NOT NULL;
    CREATE TABLE dbo.PartnerGroups (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_PartnerGroups PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        Code nvarchar(50) NOT NULL,
        Name nvarchar(250) NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_PartnerGroups_IsActive DEFAULT 1,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_PartnerGroups_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_PartnerGroups_StoreCode UNIQUE(StoreId,Code),
        CONSTRAINT UQ_PartnerGroups_StoreId UNIQUE(StoreId,Id)
    );
    CREATE TABLE dbo.Partners (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Partners PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        Code nvarchar(50) NOT NULL,
        FullName nvarchar(250) NOT NULL,
        ShortName nvarchar(100) NULL,
        Phone nvarchar(30) NULL,
        Address nvarchar(500) NULL,
        Region nvarchar(250) NULL,
        GroupId bigint NULL,
        IsCustomer bit NOT NULL,
        IsSupplier bit NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_Partners_IsActive DEFAULT 1,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Partners_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_Partners_StoreCode UNIQUE(StoreId,Code),
        CONSTRAINT UQ_Partners_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_Partners_Group FOREIGN KEY(StoreId,GroupId) REFERENCES dbo.PartnerGroups(StoreId,Id),
        CONSTRAINT CK_Partners_Role CHECK (IsCustomer=1 OR IsSupplier=1)
    );
    CREATE TABLE dbo.CashAccounts (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_CashAccounts PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        Code nvarchar(50) NOT NULL,
        Name nvarchar(250) NOT NULL,
        Method smallint NOT NULL,
        IsActive bit NOT NULL CONSTRAINT DF_CashAccounts_IsActive DEFAULT 1,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_CashAccounts_Created DEFAULT SYSUTCDATETIME(),
        CreatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_CashAccounts_StoreCode UNIQUE(StoreId,Code),
        CONSTRAINT UQ_CashAccounts_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT CK_CashAccounts_Method CHECK (Method IN (1,2))
    );
    CREATE TABLE dbo.DocumentCounters (
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        DocType smallint NOT NULL,
        BusinessYear smallint NOT NULL,
        NextNumber bigint NOT NULL CONSTRAINT DF_DocumentCounters_Next DEFAULT 1,
        CONSTRAINT PK_DocumentCounters PRIMARY KEY(StoreId,DocType,BusinessYear),
        CONSTRAINT CK_DocumentCounters_Values CHECK(DocType BETWEEN 1 AND 8 AND BusinessYear BETWEEN 1 AND 9999 AND NextNumber>0)
    );

    -- 03. Chứng từ mua/bán, trả hàng và chi tiết
    CREATE TABLE dbo.Documents (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Documents PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        DocType smallint NOT NULL,
        Number nvarchar(50) NULL,
        Status smallint NOT NULL CONSTRAINT DF_Documents_Status DEFAULT 0,
        BusinessDate date NOT NULL,
        PostedAtUtc datetime2(3) NULL,
        PartnerId bigint NULL,
        PartnerNameSnapshot nvarchar(250) NULL,
        PartnerAddressSnapshot nvarchar(500) NULL,
        OriginalDocumentId bigint NULL,
        Subtotal decimal(19,0) NOT NULL CONSTRAINT DF_Documents_Subtotal DEFAULT 0,
        DiscountAmount decimal(19,0) NOT NULL CONSTRAINT DF_Documents_Discount DEFAULT 0,
        Total decimal(19,0) NOT NULL CONSTRAINT DF_Documents_Total DEFAULT 0,
        PaidAtPosting decimal(19,0) NOT NULL CONSTRAINT DF_Documents_Paid DEFAULT 0,
        DueDate date NULL,
        Note nvarchar(1000) NULL,
        CreatedBy bigint NOT NULL REFERENCES dbo.Users(Id),
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Documents_Created DEFAULT SYSUTCDATETIME(),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        PostedBy bigint NULL REFERENCES dbo.Users(Id),
        VoidedBy bigint NULL REFERENCES dbo.Users(Id),
        VoidedAtUtc datetime2(3) NULL,
        VoidBusinessDate date NULL,
        VoidReason nvarchar(1000) NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_Documents_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_Documents_Partner FOREIGN KEY(StoreId,PartnerId) REFERENCES dbo.Partners(StoreId,Id),
        CONSTRAINT FK_Documents_Original FOREIGN KEY(StoreId,OriginalDocumentId) REFERENCES dbo.Documents(StoreId,Id),
        CONSTRAINT CK_Documents_Type CHECK(DocType IN (1,2,3,4)),
        CONSTRAINT CK_Documents_Status CHECK(Status IN (0,1,2,3)),
        CONSTRAINT CK_Documents_Amounts CHECK(Subtotal>=0 AND DiscountAmount>=0 AND DiscountAmount<=Subtotal AND Total=Subtotal-DiscountAmount AND PaidAtPosting>=0 AND PaidAtPosting<=Total),
        CONSTRAINT CK_Documents_Due CHECK(DueDate IS NULL OR DueDate>=BusinessDate),
        CONSTRAINT CK_Documents_Partner CHECK(Status NOT IN(1,3) OR (DocType NOT IN(2,4) OR PartnerId IS NOT NULL)),
        CONSTRAINT CK_Documents_Retail CHECK(Status NOT IN(1,3) OR DocType<>1 OR PartnerId IS NOT NULL OR PaidAtPosting=Total),
        CONSTRAINT CK_Documents_Original CHECK((DocType IN(3,4) AND (Status NOT IN(1,3) OR OriginalDocumentId IS NOT NULL)) OR (DocType IN(1,2) AND OriginalDocumentId IS NULL)),
        CONSTRAINT CK_Documents_NotSelf CHECK(OriginalDocumentId IS NULL OR OriginalDocumentId<>Id),
        CONSTRAINT CK_Documents_Posted CHECK(Status NOT IN(1,3) OR (Number IS NOT NULL AND PostedAtUtc IS NOT NULL AND PostedBy IS NOT NULL)),
        CONSTRAINT CK_Documents_Void CHECK((Status=3 AND VoidedBy IS NOT NULL AND VoidedAtUtc IS NOT NULL AND VoidBusinessDate IS NOT NULL AND VoidBusinessDate>=BusinessDate AND VoidReason IS NOT NULL AND LEN(TRIM(VoidReason))>0) OR (Status<>3 AND VoidedBy IS NULL AND VoidedAtUtc IS NULL AND VoidBusinessDate IS NULL AND VoidReason IS NULL))
    );
    CREATE UNIQUE INDEX UX_Documents_Number ON dbo.Documents(StoreId,DocType,Number) WHERE Number IS NOT NULL;
    CREATE TABLE dbo.DocumentLines (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_DocumentLines PRIMARY KEY,
        StoreId bigint NOT NULL,
        DocumentId bigint NOT NULL,
        [LineNo] int NOT NULL,
        ProductId bigint NOT NULL,
        WarehouseId bigint NOT NULL,
        UnitId bigint NOT NULL REFERENCES dbo.Units(Id),
        ProductNameSnapshot nvarchar(250) NOT NULL,
        ProductCodeSnapshot nvarchar(50) NOT NULL,
        UnitNameSnapshot nvarchar(250) NOT NULL,
        QuantityEntered decimal(19,6) NOT NULL,
        FactorSnapshot decimal(19,6) NOT NULL,
        QuantityBase decimal(19,6) NOT NULL,
        UnitPrice decimal(19,6) NOT NULL,
        IsPromotion bit NOT NULL CONSTRAINT DF_DocumentLines_Promotion DEFAULT 0,
        GrossAmount decimal(19,0) NOT NULL,
        AllocatedDiscount decimal(19,0) NOT NULL CONSTRAINT DF_DocumentLines_Discount DEFAULT 0,
        NetAmount decimal(19,0) NOT NULL,
        OriginalLineId bigint NULL,
        CostAmount decimal(19,0) NULL,
        CostUnitSnapshot decimal(19,6) NULL,
        CONSTRAINT UQ_DocumentLines_DocumentNo UNIQUE(DocumentId,[LineNo]),
        CONSTRAINT UQ_DocumentLines_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_DocumentLines_Document FOREIGN KEY(StoreId,DocumentId) REFERENCES dbo.Documents(StoreId,Id),
        CONSTRAINT FK_DocumentLines_Product FOREIGN KEY(StoreId,ProductId) REFERENCES dbo.Products(StoreId,Id),
        CONSTRAINT FK_DocumentLines_Warehouse FOREIGN KEY(StoreId,WarehouseId) REFERENCES dbo.Warehouses(StoreId,Id),
        CONSTRAINT FK_DocumentLines_Original FOREIGN KEY(StoreId,OriginalLineId) REFERENCES dbo.DocumentLines(StoreId,Id),
        CONSTRAINT CK_DocumentLines_Qty CHECK([LineNo]>0 AND QuantityEntered>0 AND FactorSnapshot>0 AND QuantityBase>0),
        CONSTRAINT CK_DocumentLines_Money CHECK(UnitPrice>=0 AND GrossAmount>=0 AND AllocatedDiscount>=0 AND AllocatedDiscount<=GrossAmount AND NetAmount=GrossAmount-AllocatedDiscount AND (CostAmount IS NULL OR CostAmount>=0) AND (CostUnitSnapshot IS NULL OR CostUnitSnapshot>=0)),
        CONSTRAINT CK_DocumentLines_NotSelf CHECK(OriginalLineId IS NULL OR OriginalLineId<>Id)
    );

    -- 04. Kiểm kê và số dư đầu kỳ
    CREATE TABLE dbo.InventoryCounts (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_InventoryCounts PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        WarehouseId bigint NOT NULL,
        Number nvarchar(50) NULL,
        BusinessDate date NOT NULL,
        Status smallint NOT NULL CONSTRAINT DF_InventoryCounts_Status DEFAULT 0,
        Note nvarchar(1000) NULL,
        CreatedByUserId bigint NOT NULL REFERENCES dbo.Users(Id),
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_InventoryCounts_Created DEFAULT SYSUTCDATETIME(),
        ApprovedBy bigint NULL REFERENCES dbo.Users(Id),
        PostedAtUtc datetime2(3) NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_InventoryCounts_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_InventoryCounts_Warehouse FOREIGN KEY(StoreId,WarehouseId) REFERENCES dbo.Warehouses(StoreId,Id),
        CONSTRAINT CK_InventoryCounts_Status CHECK(Status IN(0,1,2)),
        CONSTRAINT CK_InventoryCounts_Posted CHECK(Status<>1 OR (Number IS NOT NULL AND ApprovedBy IS NOT NULL AND PostedAtUtc IS NOT NULL))
    );
    CREATE UNIQUE INDEX UX_InventoryCounts_Number ON dbo.InventoryCounts(StoreId,Number) WHERE Number IS NOT NULL;
    CREATE TABLE dbo.InventoryCountLines (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_InventoryCountLines PRIMARY KEY,
        StoreId bigint NOT NULL,
        CountId bigint NOT NULL,
        ProductId bigint NOT NULL,
        ExpectedQuantityBase decimal(19,6) NOT NULL,
        ExpectedVersion binary(8) NULL,
        CountedQuantityBase decimal(19,6) NOT NULL,
        AdjustmentCost decimal(19,6) NULL,
        Reason nvarchar(1000) NOT NULL,
        DeltaQuantity decimal(19,6) NULL,
        CONSTRAINT UQ_InventoryCountLines_CountProduct UNIQUE(CountId,ProductId),
        CONSTRAINT UQ_InventoryCountLines_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_InventoryCountLines_Count FOREIGN KEY(StoreId,CountId) REFERENCES dbo.InventoryCounts(StoreId,Id),
        CONSTRAINT FK_InventoryCountLines_Product FOREIGN KEY(StoreId,ProductId) REFERENCES dbo.Products(StoreId,Id),
        CONSTRAINT CK_InventoryCountLines_Values CHECK(ExpectedQuantityBase>=0 AND CountedQuantityBase>=0 AND (AdjustmentCost IS NULL OR AdjustmentCost>=0) AND (DeltaQuantity IS NULL OR DeltaQuantity=CountedQuantityBase-ExpectedQuantityBase) AND LEN(TRIM(Reason))>0)
    );
    CREATE TABLE dbo.OpeningBatches (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_OpeningBatches PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        Number nvarchar(50) NULL,
        BusinessDate date NOT NULL,
        Status smallint NOT NULL CONSTRAINT DF_OpeningBatches_Status DEFAULT 0,
        SourceFileHash varchar(128) NULL,
        Note nvarchar(1000) NULL,
        CreatedByUserId bigint NOT NULL REFERENCES dbo.Users(Id),
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_OpeningBatches_Created DEFAULT SYSUTCDATETIME(),
        PostedByUserId bigint NULL REFERENCES dbo.Users(Id),
        PostedAtUtc datetime2(3) NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_OpeningBatches_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT CK_OpeningBatches_Status CHECK(Status IN(0,1,2)),
        CONSTRAINT CK_OpeningBatches_Posted CHECK(Status<>1 OR (Number IS NOT NULL AND PostedByUserId IS NOT NULL AND PostedAtUtc IS NOT NULL))
    );
    CREATE UNIQUE INDEX UX_OpeningBatches_Number ON dbo.OpeningBatches(StoreId,Number) WHERE Number IS NOT NULL;
    CREATE TABLE dbo.OpeningLines (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_OpeningLines PRIMARY KEY,
        StoreId bigint NOT NULL,
        BatchId bigint NOT NULL,
        Kind smallint NOT NULL,
        ProductId bigint NULL,
        WarehouseId bigint NULL,
        PartnerId bigint NULL,
        CashAccountId bigint NULL,
        QuantityBase decimal(19,6) NULL,
        ValueVnd decimal(19,0) NOT NULL,
        DueDate date NULL,
        SourceRef nvarchar(100) NULL,
        CONSTRAINT UQ_OpeningLines_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_OpeningLines_Batch FOREIGN KEY(StoreId,BatchId) REFERENCES dbo.OpeningBatches(StoreId,Id),
        CONSTRAINT FK_OpeningLines_Product FOREIGN KEY(StoreId,ProductId) REFERENCES dbo.Products(StoreId,Id),
        CONSTRAINT FK_OpeningLines_Warehouse FOREIGN KEY(StoreId,WarehouseId) REFERENCES dbo.Warehouses(StoreId,Id),
        CONSTRAINT FK_OpeningLines_Partner FOREIGN KEY(StoreId,PartnerId) REFERENCES dbo.Partners(StoreId,Id),
        CONSTRAINT FK_OpeningLines_Account FOREIGN KEY(StoreId,CashAccountId) REFERENCES dbo.CashAccounts(StoreId,Id),
        CONSTRAINT CK_OpeningLines_Value CHECK(ValueVnd>=0),
        CONSTRAINT CK_OpeningLines_Kind CHECK(
            (Kind=1 AND ProductId IS NOT NULL AND WarehouseId IS NOT NULL AND PartnerId IS NULL AND CashAccountId IS NULL AND QuantityBase IS NOT NULL AND QuantityBase>=0 AND (QuantityBase>0 OR ValueVnd=0) AND DueDate IS NULL)
            OR (Kind IN(2,3) AND ProductId IS NULL AND WarehouseId IS NULL AND PartnerId IS NOT NULL AND CashAccountId IS NULL AND QuantityBase IS NULL)
            OR (Kind=4 AND ProductId IS NULL AND WarehouseId IS NULL AND PartnerId IS NULL AND CashAccountId IS NOT NULL AND QuantityBase IS NULL AND DueDate IS NULL)
        )
    );
    CREATE UNIQUE INDEX UX_OpeningLines_SourceRef ON dbo.OpeningLines(BatchId,Kind,SourceRef) WHERE SourceRef IS NOT NULL;
    CREATE UNIQUE INDEX UX_OpeningLines_Stock ON dbo.OpeningLines(BatchId,WarehouseId,ProductId) WHERE Kind=1;
    CREATE UNIQUE INDEX UX_OpeningLines_Cash ON dbo.OpeningLines(BatchId,CashAccountId) WHERE Kind=4;

    -- 05. Kho: số dư và sổ phát sinh
    CREATE TABLE dbo.StockBalances (
        StoreId bigint NOT NULL,
        WarehouseId bigint NOT NULL,
        ProductId bigint NOT NULL,
        QuantityBase decimal(19,6) NOT NULL CONSTRAINT DF_StockBalances_Qty DEFAULT 0,
        ValueVnd decimal(19,0) NOT NULL CONSTRAINT DF_StockBalances_Value DEFAULT 0,
        LastBusinessDate date NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT PK_StockBalances PRIMARY KEY(StoreId,WarehouseId,ProductId),
        CONSTRAINT FK_StockBalances_Warehouse FOREIGN KEY(StoreId,WarehouseId) REFERENCES dbo.Warehouses(StoreId,Id),
        CONSTRAINT FK_StockBalances_Product FOREIGN KEY(StoreId,ProductId) REFERENCES dbo.Products(StoreId,Id),
        CONSTRAINT CK_StockBalances_Values CHECK(QuantityBase>=0 AND ValueVnd>=0 AND (QuantityBase>0 OR ValueVnd=0))
    );
    CREATE TABLE dbo.StockMovements (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_StockMovements PRIMARY KEY,
        StoreId bigint NOT NULL,
        WarehouseId bigint NOT NULL,
        ProductId bigint NOT NULL,
        BusinessDate date NOT NULL,
        PostedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_StockMovements_Posted DEFAULT SYSUTCDATETIME(),
        DocumentLineId bigint NULL,
        CountLineId bigint NULL,
        OpeningLineId bigint NULL,
        MovementType smallint NOT NULL,
        QuantityDelta decimal(19,6) NOT NULL,
        ValueDelta decimal(19,0) NOT NULL,
        CostUnitSnapshot decimal(19,6) NULL,
        ReversalOfId bigint NULL,
        UserId bigint NOT NULL REFERENCES dbo.Users(Id),
        CONSTRAINT UQ_StockMovements_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_StockMovements_Reversal FOREIGN KEY(StoreId,ReversalOfId) REFERENCES dbo.StockMovements(StoreId,Id),
        CONSTRAINT FK_StockMovements_Balance FOREIGN KEY(StoreId,WarehouseId,ProductId) REFERENCES dbo.StockBalances(StoreId,WarehouseId,ProductId),
        CONSTRAINT FK_StockMovements_DocumentLine FOREIGN KEY(StoreId,DocumentLineId) REFERENCES dbo.DocumentLines(StoreId,Id),
        CONSTRAINT FK_StockMovements_CountLine FOREIGN KEY(StoreId,CountLineId) REFERENCES dbo.InventoryCountLines(StoreId,Id),
        CONSTRAINT FK_StockMovements_OpeningLine FOREIGN KEY(StoreId,OpeningLineId) REFERENCES dbo.OpeningLines(StoreId,Id),
        CONSTRAINT CK_StockMovements_Values CHECK(QuantityDelta<>0 AND (CostUnitSnapshot IS NULL OR CostUnitSnapshot>=0) AND ((QuantityDelta>0 AND ValueDelta>=0) OR (QuantityDelta<0 AND ValueDelta<=0))),
        CONSTRAINT CK_StockMovements_Source CHECK(
            (MovementType=1 AND OpeningLineId IS NOT NULL AND DocumentLineId IS NULL AND CountLineId IS NULL AND ReversalOfId IS NULL AND QuantityDelta>0)
            OR (MovementType IN(2,3,4,5) AND DocumentLineId IS NOT NULL AND CountLineId IS NULL AND OpeningLineId IS NULL AND ReversalOfId IS NULL AND ((MovementType IN(2,4) AND QuantityDelta>0) OR (MovementType IN(3,5) AND QuantityDelta<0)))
            OR (MovementType=6 AND CountLineId IS NOT NULL AND DocumentLineId IS NULL AND OpeningLineId IS NULL AND ReversalOfId IS NULL)
            OR (MovementType=7 AND ReversalOfId IS NOT NULL AND DocumentLineId IS NULL AND CountLineId IS NULL AND OpeningLineId IS NULL)
        ),
        CONSTRAINT CK_StockMovements_NotSelf CHECK(ReversalOfId IS NULL OR ReversalOfId<>Id)
    );
    CREATE UNIQUE INDEX UX_StockMovements_DocLine ON dbo.StockMovements(DocumentLineId) WHERE DocumentLineId IS NOT NULL;
    CREATE UNIQUE INDEX UX_StockMovements_CountLine ON dbo.StockMovements(CountLineId) WHERE CountLineId IS NOT NULL;
    CREATE UNIQUE INDEX UX_StockMovements_OpeningLine ON dbo.StockMovements(OpeningLineId) WHERE OpeningLineId IS NOT NULL;
    CREATE UNIQUE INDEX UX_StockMovements_Reversal ON dbo.StockMovements(ReversalOfId) WHERE ReversalOfId IS NOT NULL;

    -- 06. Công nợ và thanh toán
    CREATE TABLE dbo.DebtItems (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_DebtItems PRIMARY KEY,
        StoreId bigint NOT NULL,
        PartnerId bigint NOT NULL,
        Direction smallint NOT NULL,
        SourceDocumentId bigint NULL,
        SourceOpeningLineId bigint NULL,
        IssueDate date NOT NULL,
        DueDate date NULL,
        OriginalAmount decimal(19,0) NOT NULL,
        OutstandingAmount decimal(19,0) NOT NULL,
        LastBusinessDate date NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_DebtItems_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_DebtItems_Partner FOREIGN KEY(StoreId,PartnerId) REFERENCES dbo.Partners(StoreId,Id),
        CONSTRAINT FK_DebtItems_Document FOREIGN KEY(StoreId,SourceDocumentId) REFERENCES dbo.Documents(StoreId,Id),
        CONSTRAINT FK_DebtItems_Opening FOREIGN KEY(StoreId,SourceOpeningLineId) REFERENCES dbo.OpeningLines(StoreId,Id),
        CONSTRAINT CK_DebtItems_Source CHECK((SourceDocumentId IS NOT NULL AND SourceOpeningLineId IS NULL) OR (SourceDocumentId IS NULL AND SourceOpeningLineId IS NOT NULL)),
        CONSTRAINT CK_DebtItems_Values CHECK(Direction IN(1,2) AND OriginalAmount>=0 AND OutstandingAmount>=0 AND OutstandingAmount<=OriginalAmount)
    );
    CREATE UNIQUE INDEX UX_DebtItems_Document ON dbo.DebtItems(StoreId,Direction,SourceDocumentId) WHERE SourceDocumentId IS NOT NULL;
    CREATE UNIQUE INDEX UX_DebtItems_Opening ON dbo.DebtItems(SourceOpeningLineId) WHERE SourceOpeningLineId IS NOT NULL;
    CREATE TABLE dbo.Payments (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_Payments PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        Number nvarchar(50) NULL,
        Status smallint NOT NULL CONSTRAINT DF_Payments_Status DEFAULT 0,
        Direction smallint NOT NULL,
        Purpose smallint NOT NULL,
        PartnerId bigint NULL,
        CashAccountId bigint NOT NULL,
        BusinessDate date NOT NULL,
        Amount decimal(19,0) NOT NULL,
        Note nvarchar(1000) NULL,
        SourceDocumentId bigint NULL,
        CreatedByUserId bigint NOT NULL REFERENCES dbo.Users(Id),
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_Payments_Created DEFAULT SYSUTCDATETIME(),
        UpdatedAtUtc datetime2(3) NULL,
        UpdatedByUserId bigint NULL REFERENCES dbo.Users(Id),
        PostedAtUtc datetime2(3) NULL,
        PostedByUserId bigint NULL REFERENCES dbo.Users(Id),
        VoidedByUserId bigint NULL REFERENCES dbo.Users(Id),
        VoidedAtUtc datetime2(3) NULL,
        VoidBusinessDate date NULL,
        VoidReason nvarchar(1000) NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT UQ_Payments_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_Payments_Partner FOREIGN KEY(StoreId,PartnerId) REFERENCES dbo.Partners(StoreId,Id),
        CONSTRAINT FK_Payments_Account FOREIGN KEY(StoreId,CashAccountId) REFERENCES dbo.CashAccounts(StoreId,Id),
        CONSTRAINT FK_Payments_Document FOREIGN KEY(StoreId,SourceDocumentId) REFERENCES dbo.Documents(StoreId,Id),
        CONSTRAINT CK_Payments_Amounts CHECK(Amount>0 AND Status IN(0,1,2,3)),
        CONSTRAINT CK_Payments_Direction CHECK((Direction=1 AND Purpose IN(1,3,5,8)) OR (Direction=2 AND Purpose IN(2,4,6,7))),
        CONSTRAINT CK_Payments_Source CHECK((Purpose IN(5,6,7,8) AND SourceDocumentId IS NOT NULL) OR (Purpose IN(1,2,3,4) AND SourceDocumentId IS NULL)),
        CONSTRAINT CK_Payments_Partner CHECK(Purpose NOT IN(1,2) OR PartnerId IS NOT NULL),
        CONSTRAINT CK_Payments_Posted CHECK(Status NOT IN(1,3) OR (Number IS NOT NULL AND PostedAtUtc IS NOT NULL AND PostedByUserId IS NOT NULL)),
        CONSTRAINT CK_Payments_Void CHECK((Status=3 AND VoidedByUserId IS NOT NULL AND VoidedAtUtc IS NOT NULL AND VoidBusinessDate IS NOT NULL AND VoidBusinessDate>=BusinessDate AND VoidReason IS NOT NULL AND LEN(TRIM(VoidReason))>0) OR (Status<>3 AND VoidedByUserId IS NULL AND VoidedAtUtc IS NULL AND VoidBusinessDate IS NULL AND VoidReason IS NULL))
    );
    CREATE UNIQUE INDEX UX_Payments_Number ON dbo.Payments(StoreId,Direction,Number) WHERE Number IS NOT NULL;
    CREATE UNIQUE INDEX UX_Payments_DocumentPurpose ON dbo.Payments(StoreId,SourceDocumentId,Purpose) WHERE SourceDocumentId IS NOT NULL;
    CREATE TABLE dbo.PaymentAllocations (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_PaymentAllocations PRIMARY KEY,
        StoreId bigint NOT NULL,
        PaymentId bigint NOT NULL,
        DebtItemId bigint NOT NULL,
        Amount decimal(19,0) NOT NULL,
        CONSTRAINT FK_PaymentAllocations_Payment FOREIGN KEY(StoreId,PaymentId) REFERENCES dbo.Payments(StoreId,Id),
        CONSTRAINT FK_PaymentAllocations_DebtItem FOREIGN KEY(StoreId,DebtItemId) REFERENCES dbo.DebtItems(StoreId,Id),
        CONSTRAINT UQ_PaymentAllocations_PaymentDebt UNIQUE(PaymentId,DebtItemId),
        CONSTRAINT CK_PaymentAllocations_Amount CHECK(Amount>0)
    );
    CREATE TABLE dbo.DebtMovements (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_DebtMovements PRIMARY KEY,
        StoreId bigint NOT NULL,
        DebtItemId bigint NOT NULL,
        BusinessDate date NOT NULL,
        PostedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_DebtMovements_Posted DEFAULT SYSUTCDATETIME(),
        AmountDelta decimal(19,0) NOT NULL,
        SourceDocumentId bigint NULL,
        SourcePaymentId bigint NULL,
        SourceOpeningLineId bigint NULL,
        MovementType smallint NOT NULL,
        ReversalOfId bigint NULL,
        UserId bigint NOT NULL REFERENCES dbo.Users(Id),
        CONSTRAINT UQ_DebtMovements_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_DebtMovements_Reversal FOREIGN KEY(StoreId,ReversalOfId) REFERENCES dbo.DebtMovements(StoreId,Id),
        CONSTRAINT FK_DebtMovements_Item FOREIGN KEY(StoreId,DebtItemId) REFERENCES dbo.DebtItems(StoreId,Id),
        CONSTRAINT FK_DebtMovements_Document FOREIGN KEY(StoreId,SourceDocumentId) REFERENCES dbo.Documents(StoreId,Id),
        CONSTRAINT FK_DebtMovements_Payment FOREIGN KEY(StoreId,SourcePaymentId) REFERENCES dbo.Payments(StoreId,Id),
        CONSTRAINT FK_DebtMovements_Opening FOREIGN KEY(StoreId,SourceOpeningLineId) REFERENCES dbo.OpeningLines(StoreId,Id),
        CONSTRAINT CK_DebtMovements_Amount CHECK(AmountDelta<>0),
        CONSTRAINT CK_DebtMovements_Source CHECK(
            (MovementType=1 AND SourceOpeningLineId IS NOT NULL AND SourceDocumentId IS NULL AND SourcePaymentId IS NULL AND ReversalOfId IS NULL AND AmountDelta>0)
            OR (MovementType IN(2,4) AND SourceDocumentId IS NOT NULL AND SourceOpeningLineId IS NULL AND SourcePaymentId IS NULL AND ReversalOfId IS NULL AND ((MovementType=2 AND AmountDelta>0) OR (MovementType=4 AND AmountDelta<0)))
            OR (MovementType=3 AND SourcePaymentId IS NOT NULL AND SourceDocumentId IS NULL AND SourceOpeningLineId IS NULL AND ReversalOfId IS NULL AND AmountDelta<0)
            OR (MovementType=5 AND ReversalOfId IS NOT NULL AND SourceDocumentId IS NULL AND SourcePaymentId IS NULL AND SourceOpeningLineId IS NULL)
        ),
        CONSTRAINT CK_DebtMovements_NotSelf CHECK(ReversalOfId IS NULL OR ReversalOfId<>Id)
    );
    CREATE UNIQUE INDEX UX_DebtMovements_Document ON dbo.DebtMovements(DebtItemId,SourceDocumentId,MovementType) WHERE SourceDocumentId IS NOT NULL;
    CREATE UNIQUE INDEX UX_DebtMovements_Payment ON dbo.DebtMovements(DebtItemId,SourcePaymentId,MovementType) WHERE SourcePaymentId IS NOT NULL;
    CREATE UNIQUE INDEX UX_DebtMovements_Opening ON dbo.DebtMovements(SourceOpeningLineId) WHERE SourceOpeningLineId IS NOT NULL;
    CREATE UNIQUE INDEX UX_DebtMovements_Reversal ON dbo.DebtMovements(ReversalOfId) WHERE ReversalOfId IS NOT NULL;

    -- 07. Quỹ tiền mặt/chuyển khoản
    CREATE TABLE dbo.CashBalances (
        CashAccountId bigint NOT NULL CONSTRAINT PK_CashBalances PRIMARY KEY REFERENCES dbo.CashAccounts(Id),
        BalanceVnd decimal(19,0) NOT NULL CONSTRAINT DF_CashBalances_Balance DEFAULT 0,
        LastBusinessDate date NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT CK_CashBalances_NonNegative CHECK(BalanceVnd>=0)
    );
    CREATE TABLE dbo.CashMovements (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_CashMovements PRIMARY KEY,
        StoreId bigint NOT NULL,
        CashAccountId bigint NOT NULL,
        BusinessDate date NOT NULL,
        PostedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_CashMovements_Posted DEFAULT SYSUTCDATETIME(),
        AmountDelta decimal(19,0) NOT NULL,
        PaymentId bigint NULL,
        OpeningLineId bigint NULL,
        ReversalOfId bigint NULL,
        UserId bigint NOT NULL REFERENCES dbo.Users(Id),
        CONSTRAINT UQ_CashMovements_StoreId UNIQUE(StoreId,Id),
        CONSTRAINT FK_CashMovements_Reversal FOREIGN KEY(StoreId,ReversalOfId) REFERENCES dbo.CashMovements(StoreId,Id),
        CONSTRAINT FK_CashMovements_Account FOREIGN KEY(StoreId,CashAccountId) REFERENCES dbo.CashAccounts(StoreId,Id),
        CONSTRAINT FK_CashMovements_Balance FOREIGN KEY(CashAccountId) REFERENCES dbo.CashBalances(CashAccountId),
        CONSTRAINT FK_CashMovements_Payment FOREIGN KEY(StoreId,PaymentId) REFERENCES dbo.Payments(StoreId,Id),
        CONSTRAINT FK_CashMovements_Opening FOREIGN KEY(StoreId,OpeningLineId) REFERENCES dbo.OpeningLines(StoreId,Id),
        CONSTRAINT CK_CashMovements_Amount CHECK(AmountDelta<>0),
        CONSTRAINT CK_CashMovements_Source CHECK(
            (PaymentId IS NOT NULL AND OpeningLineId IS NULL AND ReversalOfId IS NULL)
            OR (PaymentId IS NULL AND OpeningLineId IS NOT NULL AND ReversalOfId IS NULL AND AmountDelta>0)
            OR (PaymentId IS NULL AND OpeningLineId IS NULL AND ReversalOfId IS NOT NULL)
        ),
        CONSTRAINT CK_CashMovements_NotSelf CHECK(ReversalOfId IS NULL OR ReversalOfId<>Id)
    );
    CREATE UNIQUE INDEX UX_CashMovements_Payment ON dbo.CashMovements(PaymentId) WHERE PaymentId IS NOT NULL;
    CREATE UNIQUE INDEX UX_CashMovements_Opening ON dbo.CashMovements(OpeningLineId) WHERE OpeningLineId IS NOT NULL;
    CREATE UNIQUE INDEX UX_CashMovements_Reversal ON dbo.CashMovements(ReversalOfId) WHERE ReversalOfId IS NOT NULL;

    -- 08. Import, chống ghi trùng và nhật ký
    CREATE TABLE dbo.ImportBatches (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ImportBatches PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        SourceHash varchar(128) NOT NULL,
        Kind smallint NOT NULL,
        Status smallint NOT NULL CONSTRAINT DF_ImportBatches_Status DEFAULT 0,
        CreatedBy bigint NOT NULL REFERENCES dbo.Users(Id),
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_ImportBatches_Created DEFAULT SYSUTCDATETIME(),
        CommittedAtUtc datetime2(3) NULL,
        RowVersion rowversion NOT NULL,
        CONSTRAINT CK_ImportBatches_Kind CHECK(Kind BETWEEN 1 AND 6),
        CONSTRAINT CK_ImportBatches_Status CHECK(Status IN(0,1,2,3)),
        CONSTRAINT CK_ImportBatches_Commit CHECK(Status<>2 OR CommittedAtUtc IS NOT NULL)
    );
    CREATE UNIQUE INDEX UX_ImportBatches_CommittedHash ON dbo.ImportBatches(StoreId,Kind,SourceHash) WHERE Status=2;
    CREATE TABLE dbo.ImportRows (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_ImportRows PRIMARY KEY,
        BatchId bigint NOT NULL REFERENCES dbo.ImportBatches(Id),
        RowNo int NOT NULL,
        Payload nvarchar(max) NOT NULL,
        ErrorCode nvarchar(50) NULL,
        NormalizedKey nvarchar(250) NULL,
        CONSTRAINT UQ_ImportRows_BatchRow UNIQUE(BatchId,RowNo),
        CONSTRAINT CK_ImportRows_Row CHECK(RowNo>0),
        CONSTRAINT CK_ImportRows_Json CHECK(ISJSON(Payload)=1)
    );
    CREATE TABLE dbo.IdempotencyRequests (
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        UserId bigint NOT NULL REFERENCES dbo.Users(Id),
        Operation varchar(64) NOT NULL,
        [Key] uniqueidentifier NOT NULL,
        RequestHash varchar(128) NOT NULL,
        StatusCode int NOT NULL,
        ResultRef nvarchar(250) NULL,
        ResultJson nvarchar(max) NULL,
        CreatedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_IdempotencyRequests_Created DEFAULT SYSUTCDATETIME(),
        CONSTRAINT PK_IdempotencyRequests PRIMARY KEY(StoreId,UserId,Operation,[Key]),
        CONSTRAINT CK_IdempotencyRequests_Status CHECK(StatusCode BETWEEN 100 AND 599),
        CONSTRAINT CK_IdempotencyRequests_Json CHECK(ResultJson IS NULL OR ISJSON(ResultJson)=1)
    );
    CREATE TABLE dbo.AuditLogs (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditLogs PRIMARY KEY,
        StoreId bigint NOT NULL REFERENCES dbo.Stores(Id),
        UserId bigint NULL REFERENCES dbo.Users(Id),
        [Action] nvarchar(100) NOT NULL,
        EntityType nvarchar(100) NOT NULL,
        EntityId bigint NULL,
        CorrelationId uniqueidentifier NOT NULL,
        OccurredAtUtc datetime2(3) NOT NULL CONSTRAINT DF_AuditLogs_Occurred DEFAULT SYSUTCDATETIME(),
        Reason nvarchar(1000) NULL,
        ChangeSummary nvarchar(max) NULL
    );
    CREATE TABLE dbo.BackupRuns (
        Id bigint IDENTITY(1,1) NOT NULL CONSTRAINT PK_BackupRuns PRIMARY KEY,
        StartedAtUtc datetime2(3) NOT NULL CONSTRAINT DF_BackupRuns_Started DEFAULT SYSUTCDATETIME(),
        CompletedAtUtc datetime2(3) NULL,
        Status smallint NOT NULL CONSTRAINT DF_BackupRuns_Status DEFAULT 0,
        FileName nvarchar(500) NULL,
        Checksum varchar(128) NULL,
        ErrorCode nvarchar(100) NULL,
        VerifiedAtUtc datetime2(3) NULL,
        RestoreTestedAtUtc datetime2(3) NULL,
        CONSTRAINT CK_BackupRuns_Status CHECK(Status IN(0,1,2)),
        CONSTRAINT CK_BackupRuns_Completed CHECK(Status=0 OR CompletedAtUtc IS NOT NULL),
        CONSTRAINT CK_BackupRuns_Success CHECK(Status<>1 OR FileName IS NOT NULL)
    );

    -- 09. Chỉ mục cho báo cáo, tìm kiếm và đối chiếu
    CREATE INDEX IX_Products_Name ON dbo.Products(StoreId,Name) INCLUDE(Code,IsActive,DefaultSalePrice);
    CREATE INDEX IX_Products_Group ON dbo.Products(StoreId,GroupId);
    CREATE INDEX IX_Partners_Name ON dbo.Partners(StoreId,FullName) INCLUDE(Code,Phone,IsActive);
    CREATE INDEX IX_Partners_Phone ON dbo.Partners(StoreId,Phone);
    CREATE INDEX IX_Documents_Period ON dbo.Documents(StoreId,BusinessDate,DocType,Status) INCLUDE(PartnerId,Total,VoidBusinessDate);
    CREATE INDEX IX_Documents_Partner ON dbo.Documents(StoreId,PartnerId,BusinessDate);
    CREATE INDEX IX_Documents_Original ON dbo.Documents(OriginalDocumentId);
    CREATE INDEX IX_DocumentLines_ProductWarehouse ON dbo.DocumentLines(ProductId,WarehouseId,DocumentId) INCLUDE(QuantityBase,NetAmount,CostAmount);
    CREATE INDEX IX_DocumentLines_Original ON dbo.DocumentLines(OriginalLineId);
    CREATE INDEX IX_StockMovements_Period ON dbo.StockMovements(StoreId,WarehouseId,ProductId,BusinessDate,Id) INCLUDE(QuantityDelta,ValueDelta);
    CREATE INDEX IX_DebtItems_Partner ON dbo.DebtItems(StoreId,PartnerId,Direction,DueDate) INCLUDE(OutstandingAmount,IssueDate);
    CREATE INDEX IX_DebtMovements_Period ON dbo.DebtMovements(DebtItemId,BusinessDate,Id) INCLUDE(AmountDelta);
    CREATE INDEX IX_Payments_Period ON dbo.Payments(StoreId,BusinessDate,Direction,Status) INCLUDE(PartnerId,Amount);
    CREATE INDEX IX_PaymentAllocations_DebtItem ON dbo.PaymentAllocations(DebtItemId) INCLUDE(Amount,PaymentId);
    CREATE INDEX IX_CashMovements_Period ON dbo.CashMovements(CashAccountId,BusinessDate,Id) INCLUDE(AmountDelta);
    CREATE INDEX IX_AuditLogs_Time ON dbo.AuditLogs(StoreId,OccurredAtUtc);
    CREATE INDEX IX_BackupRuns_Time ON dbo.BackupRuns(StartedAtUtc);

    -- 10. View kiểm tra sai lệch. Chỉ đọc; không sửa số dư tự động.
    EXEC(N'CREATE VIEW dbo.vw_StockReconciliation AS
        SELECT b.StoreId,b.WarehouseId,b.ProductId,b.QuantityBase,b.ValueVnd,
               CAST(COALESCE(m.LedgerQuantity,0) AS decimal(19,6)) AS LedgerQuantity,
               COALESCE(m.LedgerValue,0) AS LedgerValue,
               b.QuantityBase-CAST(COALESCE(m.LedgerQuantity,0) AS decimal(19,6)) AS QuantityDifference,
               b.ValueVnd-COALESCE(m.LedgerValue,0) AS ValueDifference
        FROM dbo.StockBalances b
        OUTER APPLY (
            SELECT SUM(s.QuantityDelta) AS LedgerQuantity,SUM(s.ValueDelta) AS LedgerValue
            FROM dbo.StockMovements s
            WHERE s.StoreId=b.StoreId AND s.WarehouseId=b.WarehouseId AND s.ProductId=b.ProductId
        ) m;');
    EXEC(N'CREATE VIEW dbo.vw_DebtReconciliation AS
        SELECT d.Id AS DebtItemId,d.StoreId,d.PartnerId,d.Direction,d.OutstandingAmount,
               COALESCE(m.LedgerAmount,0) AS LedgerAmount,
               d.OutstandingAmount-COALESCE(m.LedgerAmount,0) AS Difference
        FROM dbo.DebtItems d
        OUTER APPLY (
            SELECT SUM(s.AmountDelta) AS LedgerAmount FROM dbo.DebtMovements s WHERE s.DebtItemId=d.Id
        ) m;');
    EXEC(N'CREATE VIEW dbo.vw_CashReconciliation AS
        SELECT b.CashAccountId,b.BalanceVnd,COALESCE(m.LedgerAmount,0) AS LedgerAmount,
               b.BalanceVnd-COALESCE(m.LedgerAmount,0) AS Difference
        FROM dbo.CashBalances b
        OUTER APPLY (
            SELECT SUM(s.AmountDelta) AS LedgerAmount FROM dbo.CashMovements s WHERE s.CashAccountId=b.CashAccountId
        ) m;');
    EXEC(N'CREATE VIEW dbo.vw_DocumentReconciliation AS
        SELECT d.Id AS DocumentId,d.StoreId,d.Number,d.Status,d.Subtotal,d.DiscountAmount,d.Total,
               COALESCE(l.LineGross,0) AS LineGross,COALESCE(l.LineDiscount,0) AS LineDiscount,
               COALESCE(l.LineNet,0) AS LineNet,
               d.Total-COALESCE(l.LineNet,0) AS TotalDifference
        FROM dbo.Documents d
        OUTER APPLY (
            SELECT SUM(x.GrossAmount) AS LineGross,SUM(x.AllocatedDiscount) AS LineDiscount,
                   SUM(x.NetAmount) AS LineNet
            FROM dbo.DocumentLines x WHERE x.DocumentId=d.Id
        ) l
        WHERE d.Status IN(1,3);');
    EXEC(N'CREATE VIEW dbo.vw_SalesProfitMovements AS
        SELECT d.StoreId,d.Id AS DocumentId,l.Id AS DocumentLineId,d.PartnerId,l.ProductId,l.WarehouseId,
               d.BusinessDate,CAST(CASE WHEN d.DocType=1 THEN l.NetAmount ELSE -l.NetAmount END AS decimal(19,0)) AS NetRevenue,
               CAST(CASE WHEN d.DocType=1 THEN l.CostAmount ELSE -l.CostAmount END AS decimal(19,0)) AS CostOfGoodsSold,
               CAST(0 AS bit) AS IsReversal
        FROM dbo.Documents d JOIN dbo.DocumentLines l ON l.DocumentId=d.Id
        WHERE d.DocType IN(1,3) AND d.Status IN(1,3)
        UNION ALL
        SELECT d.StoreId,d.Id,l.Id,d.PartnerId,l.ProductId,l.WarehouseId,d.VoidBusinessDate,
               CAST(CASE WHEN d.DocType=1 THEN -l.NetAmount ELSE l.NetAmount END AS decimal(19,0)),
               CAST(CASE WHEN d.DocType=1 THEN -l.CostAmount ELSE l.CostAmount END AS decimal(19,0)),CAST(1 AS bit)
        FROM dbo.Documents d JOIN dbo.DocumentLines l ON l.DocumentId=d.Id
        WHERE d.DocType IN(1,3) AND d.Status=3;');

    -- 11. Dữ liệu nền chưa có tài khoản hoặc số dư kinh doanh
    INSERT dbo.Roles(Code,Name) VALUES
        (N'Admin',N'Chủ cửa hàng / quản trị viên'),
        (N'Cashier',N'Nhân viên bán hàng'),
        (N'Warehouse',N'Nhân viên kho');
    INSERT dbo.Permissions(Code,Name) VALUES
        (N'CatalogRead',N'Xem danh mục'),
        (N'CatalogWrite',N'Quản lý danh mục'),
        (N'OpeningPost',N'Ghi số dư đầu kỳ'),
        (N'SalePost',N'Ghi hóa đơn bán'),
        (N'SaleReturnPost',N'Ghi trả hàng bán'),
        (N'PurchasePost',N'Ghi hóa đơn mua'),
        (N'PurchaseReturnPost',N'Ghi trả hàng mua'),
        (N'CashReceiptPost',N'Ghi phiếu thu'),
        (N'CashExpensePost',N'Ghi phiếu chi'),
        (N'InventoryRead',N'Xem số lượng tồn kho'),
        (N'InventoryCountDraft',N'Lập nháp kiểm kê'),
        (N'InventoryAdjustPost',N'Duyệt điều chỉnh kho'),
        (N'VoidDocument',N'Hủy chứng từ'),
        (N'DebtReadAll',N'Xem toàn bộ công nợ'),
        (N'CashReport',N'Xem sổ thu chi'),
        (N'ProfitReport',N'Xem lợi nhuận'),
        (N'CostRead',N'Xem giá vốn'),
        (N'UserAdmin',N'Quản lý người dùng'),
        (N'BackupManage',N'Quản lý sao lưu'),
        (N'AuditRead',N'Xem nhật ký'),
        (N'SettingsWrite',N'Cài đặt hệ thống');
    INSERT dbo.RolePermissions(RoleId,PermissionId)
        SELECT r.Id,p.Id FROM dbo.Roles r CROSS JOIN dbo.Permissions p
        WHERE r.Code=N'Admin';
    INSERT dbo.RolePermissions(RoleId,PermissionId)
        SELECT r.Id,p.Id FROM dbo.Roles r CROSS JOIN dbo.Permissions p
        WHERE (r.Code=N'Cashier' AND p.Code IN(N'CatalogRead',N'SalePost',N'SaleReturnPost',N'CashReceiptPost',N'InventoryRead'))
           OR (r.Code=N'Warehouse' AND p.Code IN(N'CatalogRead',N'PurchasePost',N'PurchaseReturnPost',N'InventoryRead',N'InventoryCountDraft'));
    INSERT dbo.Units(Code,Name) VALUES
        (N'CAI',N'Cái'),(N'BO',N'Bộ'),(N'HOP',N'Hộp'),(N'THUNG',N'Thùng'),
        (N'BAO',N'Bao'),(N'CHAI',N'Chai'),(N'LON',N'Lon'),(N'VIEN',N'Viên'),
        (N'KG',N'Kilôgam'),(N'G',N'Gam'),(N'TAN',N'Tấn'),
        (N'LIT',N'Lít'),(N'M',N'Mét'),(N'M2',N'Mét vuông'),(N'M3',N'Mét khối');

    COMMIT TRANSACTION;
    PRINT N'Đã tạo schema SalesManagement MVP và dữ liệu nền. Tạo admin qua API bootstrap an toàn.';
    SELECT COUNT(*) AS UserTableCount FROM sys.tables WHERE is_ms_shipped=0;
    SELECT COUNT(*) AS ViewCount FROM sys.views WHERE is_ms_shipped=0;
    SELECT Code,Name FROM dbo.Roles ORDER BY Id;
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
GO

