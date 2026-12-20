# Thiết kế cơ sở dữ liệu logic

SM-DB | Thiết kế logic v0.1.0 | Schema vật lý v0.1.1 | SQL Server 2022/2025 và EF Core

## 1. Quy ước

Tên thực thể bằng tiếng Anh, PascalCase trong C#, tên bảng theo quy ước migration. PK bigint IDENTITY mặc định; FK bigint, NOT NULL trừ khi ghi '?'. uniqueidentifier cho IdempotencyKey. RowVersion rowversion cho bảng mutable. CreatedAtUtc datetime2, CreatedByUserId; UpdatedAtUtc, UpdatedByUserId cho bảng mutable. Ngày nghiệp vụ date; thời điểm server UTC; timezone giao diện Việt Nam. Tên/mô tả NVARCHAR, mã VARCHAR/NVARCHAR tùy Unicode, không ép tên tiếng Việt thành ASCII. Mã hữu dụng duy nhất khi chuẩn hóa trim/case; xác định collation tìm kiếm có dấu và không dấu bằng test. Số lượng cơ sở decimal(19,6), hệ số decimal(19,6), đơn giá/giá vốn decimal(19,6), tiền đã ghi sổ decimal(19,0) VND. Tính trung gian C# decimal với kiểm tra overflow; không dùng float. CHECK hạn chế số lượng/giá âm theo từng trường; các sổ có số delta có dấu. Dùng FK Restrict/NoAction cho lịch sử, soft deactivate danh mục.

Các bảng dưới mô tả schema logic. Dùng baseline SQL v0.1.1 và Fluent mapping để xác định kiểu và độ dài cột cụ thể. Enum lưu smallint và được xác thực theo nghiệp vụ. Snapshot lưu thông tin hiển thị theo chứng từ đã ghi để giữ nội dung bản in khi danh mục thay đổi.

## 2. Bảng và quan hệ

| Bảng | Trường chủ yếu | Ràng buộc / chức năng |
|---|---|---|
| Stores | Id, Name, Address?, Phone?, Currency, TimeZone, DefaultWarehouseId? | Một store triển khai MVP; StoreId trên dữ liệu nghiệp vụ; chọn một store ở server |
| Users | Id, UsernameNormalized, DisplayName, PasswordHash, IsActive, MustChangePassword, SecurityVersion, RowVersion | UQ UsernameNormalized; hash Identity nếu dùng Identity map tương ứng |
| Roles / Permissions | Id, Code, Name | UQ Code |
| UserRoles / RolePermissions | UserId, RoleId / RoleId, PermissionId | PK composite; FK; revoke theo SecurityVersion |
| AuthSessions | Id, UserId, RefreshTokenHash, ExpiresAtUtc, RevokedAtUtc?, SecurityVersion | UQ token hash; không lưu token raw |
| ProductGroups | Id, StoreId, Code, Name, ParentId?, IsActive | UQ StoreId+Code; nếu dùng cây nhóm, ngăn vòng lặp |
| Units | Id, Code, Name, IsActive | UQ Code |
| Products | Id, StoreId, Code, Name, GroupId?, Type?, BaseUnitId, DefaultSalePrice, LastPurchasePrice?, MinStockBase, IsActive, RowVersion | UQ Store+Code; giá/ngưỡng >=0; đơn vị cơ sở không thay đổi khi có phát sinh |
| ProductUnits | Id, ProductId, UnitId, FactorToBase, Barcode?, IsActive, RowVersion | UQ Product+Unit; barcode duy nhất trong store qua bảng mapping hoặc kiểm tra/index phù hợp; factor>0; base factor=1 |
| PartnerGroups | Id, StoreId, Code, Name, IsActive | UQ Store+Code |
| Partners | Id, StoreId, Code, FullName, ShortName?, Phone?, Address?, Region?, GroupId?, IsCustomer, IsSupplier, IsActive, RowVersion | UQ Store+Code; ít nhất một vai trò |
| Warehouses | Id, StoreId, Code, Name, IsActive, RowVersion | UQ Store+Code |
| CashAccounts | Id, StoreId, Code, Name, Method(Cash/BankTransfer), IsActive, RowVersion | UQ Store+Code; quỹ và ngân hàng tách số dư |
| DocumentCounters | StoreId, DocType, BusinessYear, NextNumber | PK composite; cấp số trong transaction, số unique |
| Documents | Id, StoreId, DocType, Number?, Status, BusinessDate, PostedAtUtc?, PartnerId?, PartnerNameSnapshot?, PartnerAddressSnapshot?, OriginalDocumentId?, Subtotal, DiscountAmount, Total, PaidAtPosting, DueDate?, Note?, CreatedBy, PostedBy?, VoidedBy?, VoidedAtUtc?, VoidReason?, RowVersion | UQ Store+DocType+Number filtered khi Number not null; Posted totals immutable; sale khách lẻ allowed fully paid; OriginalDocumentId bắt buộc cho return |
| DocumentLines | Id, DocumentId, LineNo, ProductId, WarehouseId, UnitId, ProductNameSnapshot, ProductCodeSnapshot, UnitNameSnapshot, QuantityEntered, FactorSnapshot, QuantityBase, UnitPrice, IsPromotion, GrossAmount, AllocatedDiscount, NetAmount, OriginalLineId?, CostAmount?, CostUnitSnapshot? | UQ Document+LineNo; Quantity>0; factor>0; OriginalLineId cho return; snapshot bất biến khi post |
| StockBalances | StoreId, WarehouseId, ProductId, QuantityBase, ValueVnd, LastBusinessDate?, RowVersion | PK composite; qty>=0; value>=0; qty=0 => value=0; projection khóa khi post |
| StockMovements | Id, StoreId, WarehouseId, ProductId, BusinessDate, PostedAtUtc, DocumentLineId?, CountLineId?, OpeningLineId?, MovementType, QuantityDelta, ValueDelta, CostUnitSnapshot?, ReversalOfId?, UserId | Bất biến; nguồn đúng một loại; UQ nguồn nghiệp vụ và reversal khi áp dụng; số lượng có dấu khác 0, value có thể 0 |
| DebtItems | Id, StoreId, PartnerId, Direction(AR/AP), SourceDocumentId?, SourceOpeningLineId?, IssueDate, DueDate?, OriginalAmount, OutstandingAmount, RowVersion | Một khoản nợ cho một nguồn/chiều; original>=0, 0<=outstanding<=original; projection theo khoản |
| DebtMovements | Id, DebtItemId, BusinessDate, PostedAtUtc, AmountDelta, SourceDocumentId?, SourcePaymentId?, SourceOpeningLineId?, MovementType, ReversalOfId?, UserId | Append-only; dấu tăng/giảm khoản phải thu/trả; source và loại đủ để chống trùng |
| Payments | Id, StoreId, Number?, Status, Direction(In/Out), Purpose(SettleAR/SettleAP/OtherIncome/OtherExpense), PartnerId?, CashAccountId, BusinessDate, Amount, Note?, SourceDocumentId?, PostedAtUtc?, RowVersion | UQ số theo store/type; Amount>0; thanh toán kèm chứng từ do server tạo, không lập lại; refund theo source |
| PaymentAllocations | Id, PaymentId, DebtItemId, Amount | UQ Payment+DebtItem; amount>0; tổng khớp phần thu/chi đối trừ; FK |
| CashBalances | CashAccountId, BalanceVnd, LastBusinessDate?, RowVersion | PK account; số dư dự kiến không âm theo BR-10 |
| CashMovements | Id, StoreId, CashAccountId, BusinessDate, PostedAtUtc, AmountDelta, PaymentId?, OpeningLineId?, ReversalOfId?, UserId | Append-only; nguồn đúng một loại; UQ nguồn/reversal phù hợp |
| InventoryCounts | Id, StoreId, WarehouseId, BusinessDate, Status, Note, ApprovedBy?, RowVersion | Duyệt admin; số đếm snapshot |
| InventoryCountLines | Id, CountId, ProductId, ExpectedQuantityBase, ExpectedVersion, CountedQuantityBase, AdjustmentCost?, Reason, DeltaQuantity? | UQ Count+Product; counted>=0; số thực kiểm và version để kiểm tra stale |
| OpeningBatches | Id, StoreId, BusinessDate, Status, SourceFileHash?, Note, RowVersion | Admin; post một lần; chặn mở lại nếu đã có phát sinh liên quan |
| OpeningLines | Id, BatchId, Kind(Stock/AR/AP/Cash), ProductId?, WarehouseId?, PartnerId?, CashAccountId?, QuantityBase?, ValueVnd, DueDate?, SourceRef? | CHECK đúng trường theo loại; Value>=0; UQ nguồn trong batch; mỗi khoản nợ đầu kỳ nhận diện riêng |
| ImportBatches / ImportRows | Id, StoreId, SourceHash, Kind, Status, CreatedBy / BatchId, RowNo, Payload, ErrorCode?, NormalizedKey? | Preview, validate, báo dòng lỗi, commit một lần; giới hạn file, xóa dữ liệu tạm theo retention |
| IdempotencyRequests | StoreId, UserId, Operation, Key, RequestHash, StatusCode, ResultRef, CreatedAtUtc | UQ Store+User+Operation+Key; lưu cùng transaction nghiệp vụ; giữ đủ vòng đời giao dịch, không hết hạn sớm gây trùng |
| AuditLogs | Id, StoreId, UserId?, Action, EntityType, EntityId?, CorrelationId, OccurredAtUtc, Reason?, ChangeSummary? | Append-only, không chứa token/password; quyền admin |
| BackupRuns | Id, StartedAtUtc, CompletedAtUtc?, Status, FileName?, Checksum?, ErrorCode?, VerifiedAtUtc?, RestoreTestedAtUtc? | Không lưu thông tin xác thực; bản backup thật ngoài DB |

Lưu ý implement: Payments xử lý tiền thu/chi kèm hóa đơn, trả hàng hoàn tiền bằng direction và liên kết source tương ứng; Purpose mở rộng SaleReceipt, PurchasePayment, SaleRefund, PurchaseRefund để phân biệt báo cáo và kiểm soát quyền. DebtMovements cho trả hàng không dùng PaymentAllocations nếu giảm trực tiếp khoản nợ. Payment allocations không được xóa/sửa sau post; đảo tạo movement đối ứng theo liên kết. Hủy hợp lệ cập nhật trạng thái master và thêm reversal ledger thay vì sửa dòng gốc. Thêm trường ReversalOfDocumentId/PaymentId khi cần truy xuất chứng từ hủy; giữ số chứng từ gốc. Đề xuất UNIQUE (ReversalOfId) filtered và unique source+movement type cho mỗi ledger. Các loại balance có thể cần thêm LastBusinessDate nhất quán dựa trên BR-02.

## 3. Quan hệ tiêu biểu

```mermaid
erDiagram
  PARTNERS ||--o{ DOCUMENTS : partner
  DOCUMENTS ||--|{ DOCUMENT_LINES : contains
  PRODUCTS ||--o{ DOCUMENT_LINES : item
  WAREHOUSES ||--o{ STOCK_MOVEMENTS : location
  DOCUMENT_LINES ||--o{ STOCK_MOVEMENTS : posts
  DOCUMENTS ||--o{ DEBT_ITEMS : creates
  DEBT_ITEMS ||--o{ DEBT_MOVEMENTS : ledger
  PAYMENTS ||--o{ PAYMENT_ALLOCATIONS : applies
  DEBT_ITEMS ||--o{ PAYMENT_ALLOCATIONS : settled
  PAYMENTS ||--o{ CASH_MOVEMENTS : posts
```

## 4. Chỉ mục dự kiến

- Documents(StoreId, BusinessDate, DocType, Status) INCLUDE PartnerId, Total; Documents(StoreId, PartnerId, BusinessDate); unique số.
- DocumentLines(DocumentId, LineNo); (ProductId, WarehouseId, DocumentId); (OriginalLineId).
- Products(StoreId, Name) và mã; ProductUnits barcode scoped store qua mapping tương ứng. Tìm gần đúng theo tên cần đo thực tế, không mặc định scan vô hạn.
- StockMovements(StoreId, WarehouseId, ProductId, BusinessDate, Id) INCLUDE QuantityDelta, ValueDelta; StockBalances composite PK.
- DebtItems(StoreId, PartnerId, Direction, DueDate); DebtMovements(DebtItemId, BusinessDate, Id); PaymentAllocations(DebtItemId).
- CashMovements(CashAccountId, BusinessDate, Id); AuditLogs(StoreId, OccurredAtUtc), Idempotency unique.
- FK index nơi truy vấn thường dùng; đo execution plan trước khi thêm nhiều index.

## 5. Bất biến và truy vấn đối chiếu

- StockBalances.QuantityBase = SUM(StockMovements.QuantityDelta) và ValueVnd = SUM(ValueDelta) trên cùng khóa (không sửa trực tiếp).
- DebtItems.OutstandingAmount = SUM(DebtMovements.AmountDelta) theo khoản; không âm hoặc vượt OriginalAmount. AR/AP tách, không tự động bù trừ.
- CashBalances.BalanceVnd = SUM(CashMovements.AmountDelta) theo account.
- Document.Total = SUM(DocumentLines.NetAmount); subtotal = SUM gross; discount = SUM allocated; thanh toán kèm <= total.
- Báo cáo kỳ dùng BusinessDate, ledger bao gồm reversal đúng ngày ghi; số cuối = số đầu + tăng - giảm. Doanh thu/giá vốn sử dụng dòng đã ghi và reversal/return theo ngày, không bỏ dòng gốc vì master hiện Voided.
- Các query đối chiếu trả sai lệch theo entity, ghi audit, admin xử lý bằng chứng từ hợp lệ. Không chạy “tính lại công nợ” sửa số dư vô căn cứ.
- Mọi posting idempotent và atomic; ghi số/ledger/projection/allocations/audit cần cùng transaction.

## 6. Migration & kiểm thử

T03 dùng **SQL-first**. [SalesManagement.sql](SalesManagement.sql) v0.1.1 là baseline schema vật lý cho SQL Server 2022/2025. Script có 35 bảng, 5 view và seed nền cho vai trò, quyền, đơn vị. Các phần trên mô tả mô hình logic. Tên, kiểu, khóa và ràng buộc lưu trữ cụ thể theo script và mapping EF Core. Tạo tài khoản admin, dữ liệu giả lập nghiệp vụ và dữ liệu đầu kỳ qua quy trình riêng.

Mapping dùng alternate key cho khóa đích của FK. Các `UNIQUE` còn lại được EF biểu diễn bằng unique index cùng tên để giữ khả năng sửa thuộc tính như thứ tự dòng chứng từ nháp. Ràng buộc vật lý vẫn do baseline SQL định nghĩa. Dòng bình luận về EF migration trong đầu script ghi lại bối cảnh khi tạo baseline. Quy trình hiện hành là SQL-first theo mục này.

- Instance hiện hữu `TUAN-VI\MSI` dùng schema đã khởi tạo. Ngày 20/12/2026, ca catalog đọc-only đạt với 35 bảng và 5 view. Đối chiếu riêng qua `sys.*` cũng khớp số lượng khóa, ràng buộc, chỉ mục và toàn bộ 269 tên khai báo trong baseline v0.1.1. Tên tự sinh của một số FK được loại khỏi phép so tên và vẫn được tính trong tổng số FK.
- Giữ nguyên file baseline. Với lần đổi schema đầu tiên, thêm script SQL có phiên bản riêng. Script cần kiểm tra trạng thái schema trước khi ghi, quản lý transaction phù hợp và ghi phiên bản sau khi áp dụng thành công. Giữ cùng commit với cập nhật mapping EF Core và kiểm thử. Dùng script SQL làm lịch sử thay đổi, không chạy `dotnet ef database update` hay tự chạy migration khi API khởi động.
- Với database trống mới, bootstrap bằng baseline trong môi trường SQL Server thử nghiệm tách biệt. Baseline chứa tên database `SalesManagement` trong `USE` và kiểm tra `DB_NAME()`. Chuẩn bị bản test có tên riêng hoặc dùng instance test tách biệt trước khi chạy. Dữ liệu fixture phải giả lập. Thử nâng cấp và phục hồi trên bản sao trước khi áp dụng script thay đổi đã được duyệt cho database đang dùng.

### Nghiệm thu trên database thử nghiệm

1. Chọn SQL Server 2022 hoặc 2025 dành cho test có chứng chỉ tin cậy. Kiểm tra `@@SERVERNAME`, `SERVERPROPERTY('ProductVersion')` và `DB_NAME()` trước khi chạy script. Khi dùng tên `SalesManagement` nguyên bản của baseline, instance test phải tách biệt với `TUAN-VI\MSI`. Nếu dùng tên database khác, chỉ đổi tên ở các lệnh tạo, chọn và kiểm tra database trong bản sao test của script.
2. Chạy bootstrap một lần trên database test mới. Xác nhận 35 bảng, 5 view, 3 vai trò, 21 quyền, 31 liên kết vai trò–quyền, 15 đơn vị và 0 tài khoản. Chạy `SqlServerCatalogTests` trỏ vào database test để đối chiếu cột qua EF Core.
3. Chạy [fixture SQL T03](scripts/verify-sql-baseline.sql) trên database test mới có tiền tố `SalesManagement_T03_`. Fixture kiểm tra seed nền, đối chiếu ledger với projection cho kho, phải thu và quỹ, xác nhận khóa idempotency, số khởi tạo counter, CHECK tồn âm và `rowversion`. Phần diễn tập thêm cột và ghi dữ liệu trong transaction rồi rollback cùng fixture. Bộ đếm `IDENTITY` và `rowversion` của database test có thể tăng sau khi rollback.
4. Khi có script thay đổi schema phiên bản tiếp theo, chạy script đó trên database test đã bootstrap và chứa dữ liệu giả lập, kiểm tra lại catalog, dữ liệu và khả năng phục hồi. Diễn tập rollback của T03 kiểm chứng nền tảng transaction SQL. Nghiệm thu bản nâng cấp cụ thể thuộc lần phát hành có migration tương ứng.

Lệnh chạy fixture trên database riêng đã bootstrap, dùng SQLCMD ODBC với Windows Authentication và xác minh chứng chỉ:

```powershell
sqlcmd -S 'tcp:TUAN-VI\MSI' -d 'SalesManagement_T03_20261220_001' -E -N -I -b -i 'scripts/verify-sql-baseline.sql'
```

Tham khảo [các phương án quản lý schema EF Core](https://learn.microsoft.com/en-us/ef/core/managing-schemas/).

## 7. Lưu trữ xác thực T04

T04 dùng các bảng `Users`, `AuthSessions`, `Roles`, `Permissions`, `UserRoles`, `RolePermissions`, `Stores` và `AuditLogs` có sẵn trong baseline v0.1.1. Mật khẩu giữ dạng hash ASP.NET Core Identity. `AuthSessions` giữ hash refresh token và phiên bản bảo mật, cùng thời điểm hết hạn và thu hồi. Cập nhật quyền, vô hiệu hóa tài khoản và đổi hoặc đặt lại mật khẩu tăng `SecurityVersion` và thu hồi phiên trong transaction. Audit lưu ID người thao tác từ phiên đã xác minh. Sự kiện bootstrap chạy ngoài HTTP có `UserId` rỗng và `EntityId` là ID Admin mới.
