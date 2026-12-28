# Kiến trúc kỹ thuật

SM-ARC | v0.1.0 | Baseline 17/12/2026 | Cập nhật T11-B ngày 28/12/2026

## 1. Quyết định kiến trúc

| ID | Quyết định | Lý do và đánh đổi |
|---|---|---|
| ADR-01 | WinForms .NET 10 LTS | Giao diện bảng và biểu mẫu, dễ tạo nhanh; tùy biến sâu tốn thời gian hơn WPF. |
| ADR-02 | ASP.NET Core REST API đơn khối theo module | Một dịch vụ tập trung quy tắc nghiệp vụ và phân quyền; cần cấu hình HTTPS, vận hành server. |
| ADR-03 | SQL Server trên cùng máy với API. Phát triển trên SQL Server 2022 Developer `TUAN-VI\MSI`, SQL Server 2025 Express là đề xuất triển khai. | Kiểm soát giao dịch đồng thời và hỗ trợ Windows. Kiểm tra giới hạn tài nguyên, OS và điều kiện cấp phép trước khi triển khai. |
| ADR-04 | EF Core, SQL operation nguyên tử nơi cần khóa | CRUD thuận tiện; nghiệp vụ kho phải kiểm soát cạnh tranh rõ ràng. |
| ADR-05 | Online trong LAN, không đồng bộ offline | Giảm xung đột; server/LAN là điểm phụ thuộc. Nháp chưa ghi sổ có thể giữ trong bộ nhớ. |
| ADR-06 | Ledger append-only và projection số dư | Audit, báo cáo theo kỳ, đối chiếu thuận tiện; phải đảm bảo transaction đồng nhất. |
| ADR-07 | HTTPS + xác thực tài khoản nội bộ + authorization server | Bảo vệ dữ liệu và phân quyền; cần cài chứng chỉ tin cậy và quản lý tài khoản. |

## 2. Topology triển khai

```mermaid
flowchart TD
  A["PC bán hàng"] -->|HTTPS LAN| S["API trên Windows"]
  B["PC kho"] -->|HTTPS LAN| S
  C["PC quản lý"] -->|HTTPS LAN| S
  S --> D["SQL Server Express"]
  S --> E["Dịch vụ sao lưu"]
  E --> F["Thiết bị lưu bản sao"]
```

Server vật lý có thể là máy chính sẵn có nếu đủ ổn định và dung lượng, có địa chỉ LAN ổn định. SQL chỉ lắng nghe nội bộ server hoặc giới hạn kết nối cục bộ, không truy cập trực tiếp từ Desktop. Client URL cấu hình, API port do cài đặt chọn (ví dụ 7443), firewall mạng riêng chỉ cho các máy/subnet được phép; không port-forward Internet. Cert khớp hostname, được cài trust đúng cách ở máy khách. Không hard-code IP, mật khẩu hoặc bỏ xác minh TLS. Không cần cloud trong MVP.

## 3. Solution và quan hệ phụ thuộc

```text
SalesManagement.sln
AGENTS.md ... README.md
src/
  SalesManagement.Desktop/      # WinForms, navigation, presenters, API client
  SalesManagement.Api/          # endpoints, auth, middleware, DI, background worker
  SalesManagement.Core/         # domain, use cases, interfaces, business rules
  SalesManagement.Infrastructure/ # EF, migrations, persistence, backup services
  SalesManagement.Contracts/    # DTO & API contract, error codes
tests/
  SalesManagement.Tests/        # unit, integration, test fixtures
```

Desktop -> Contracts; Api -> Core, Contracts và Infrastructure (composition root); Infrastructure -> Core; Core không phụ thuộc giao diện/ORM; Tests tùy loại. DTO khác entity. Tách domain theo Catalog, Sales, Purchasing, Inventory, ReceivablesPayables, Cash, Reporting, Administration. Không xây microservices, event broker hoặc framework CQRS riêng trong MVP. UI không chứa chuỗi kết nối SQL.

Các project hiện nằm cùng cấp với solution. Các thư mục `src` và `tests` là nhóm trong solution. Infrastructure ánh xạ baseline SQL v0.1.1 qua EF Core 10.0.16. Schema được quản lý bằng script SQL có phiên bản. [DATABASE.md](DATABASE.md#6-migration--kiểm-thử)

## 4. API dự kiến (/api/v1)

JSON UTF-8, ngày kinh doanh ISO 8601 YYYY-MM-DD, thời điểm UTC có offset Z, số decimal, tiền VND; API không tin số tổng từ client, dùng mã định danh UUID cho khóa yêu cầu retry và khóa entity dạng bigint (JSON biểu diễn số nguyên an toàn hoặc chuỗi nếu cần). Danh sách phân trang page/pageSize mặc định 1/50 tối đa 200; sort whitelist; search theo mã/tên/barcode; filter có phạm vi quyền. Error dùng ProblemDetails với code ổn định, traceId và fieldErrors; không tiết lộ SQL stacktrace. Auth 401, thiếu quyền 403, không tồn tại 404, dữ liệu nghiệp vụ sai 422, xung đột/thiếu tồn thay đổi 409, 503 khi dịch vụ phụ thuộc không sẵn sàng. Tạo thành công 201 hoặc 200 với bản ghi cũ nếu retry cùng khóa; GET không thay đổi dữ liệu.

| Endpoint | Phương thức và nghiệp vụ |
|---|---|
| /auth/login, /auth/refresh, /auth/logout, /auth/change-password | POST; phiên đăng nhập, refresh rotation/revoke |
| /auth/me | GET tên đăng nhập, tên hiển thị, tên cửa hàng, mã vai trò và quyền hiện hành của phiên đã đổi mật khẩu |
| /users, /users/{id}, /users/{id}/reset-password, /roles | GET/POST/PATCH theo chức năng. Các thao tác yêu cầu `UserAdmin` |
| /settings | GET/PATCH thông tin cửa hàng với `SettingsWrite` |
| /products, /units, /product-groups | GET danh sách/chi tiết, POST tạo, PATCH cập nhật, PATCH `/{id}/status` |
| /partners, /partner-groups, /warehouses, /cash-accounts | GET danh sách/chi tiết, POST tạo, PATCH cập nhật, PATCH `/{id}/status` |
| /stock/availability | GET theo warehouseId, productId; thông tin tồn và thời điểm |
| /documents | GET/POST nháp với docType; filter; POST tạo nháp |
| /documents/{id} | GET/PATCH nháp; rowVersion/If-Match |
| /documents/{id}/post, /documents/{id}/void | POST với Idempotency-Key, expectedVersion, lý do hủy |
| /documents/{id}/print-data | GET dữ liệu in từ snapshot, theo quyền |
| /payments, /payments/{id} | GET danh sách/chi tiết phiếu độc lập, POST tạo nháp, PATCH sửa nháp kèm expectedVersion |
| /payments/open-debts, /payments/fifo | GET khoản nợ dương theo partnerId/direction và gợi ý phân bổ theo IssueDate/ID |
| /payments/{id}/post, /payments/{id}/void | POST ghi sổ kèm expectedVersion và Idempotency-Key. Hủy thuộc T12 |
| /inventory-counts | GET/POST/PATCH nháp kiểm kê |
| /inventory-counts/{id}/post | POST admin; kiểm tra snapshot/expectedVersion |
| /opening-batches, /opening-batches/file | POST xem trước nhập tay hoặc CSV/XLSX; GET danh sách và chi tiết |
| /opening-batches/{id}/post, /opening-batches/{id}/reconciliation | POST ghi sổ có idempotency; GET đối chiếu |
| /imports, /imports/{id}, /imports/templates/{kind} | POST preview danh mục CSV/XLSX; GET danh sách, chi tiết và mẫu |
| /imports/{id}/commit | POST commit danh mục có idempotency |
| /reports/stock-summary, /reports/stock-ledger | GET kỳ/kho/mặt hàng |
| /reports/debt-summary, /reports/debt-ledger, /reports/cash-ledger | GET kỳ/đối tác/chiều/phương thức |
| /reports/sales, /reports/purchases, /reports/gross-profit, /reports/dashboard | GET kỳ/filter theo quyền |
| /admin/backups, /admin/reconciliation, /admin/audit | GET; POST yêu cầu backup/đối chiếu admin; restore theo quy trình tách khỏi API công cộng |
| /health/live, /health/ready | GET thông tin tối thiểu; readiness check DB |

Ví dụ lệnh ghi sổ client gửi `POST /api/v1/documents/123/post`, header `Idempotency-Key: <UUID>` và body `{"expectedVersion":"<rowversion-base64>"}`. Server xác minh version, snapshot giá/đơn vị, quyền, đối tác, hạn nợ, tồn kho, tiền; trả `{"id":123,"number":"BH-2026-000001","status":"Posted","total":1750000,"paid":500000,"outstanding":1250000}` (minh họa). Khi phản hồi mất, client giữ key gốc, hỏi lại trạng thái bằng GET hoặc retry POST cùng key, không sinh key mới cho cùng ý định. Cùng key nhưng khác payload => 409 IDEMPOTENCY_MISMATCH.

Danh mục T06 phân trang từ 1, mặc định 50 và tối đa 200 mục. `sort` nhận `code`, `name` hoặc `id`, có `descending`. Lọc theo `isActive`, `search`, và theo nhóm, loại hoặc vai trò đối tác tùy tài nguyên. Cập nhật gửi DTO chỉnh sửa đầy đủ kèm `rowVersion` Base64. Đổi trạng thái gửi `isActive` và `rowVersion` tới `/{id}/status`. Trùng khóa hoặc phiên bản cũ trả 409, dữ liệu vi phạm quy tắc trả 422. ProblemDetails dùng mã lỗi ổn định và `fieldErrors` khi xác định được trường.

Import T07 lưu metadata preview và các dòng gốc/chuẩn hóa ở `ImportBatches` và `ImportRows`. Đầu kỳ lưu nháp trong `OpeningBatches`, `OpeningLines` và kết quả preview trong `IdempotencyRequests.ResultJson`, giữ thông tin đơn vị và hệ số đã xem. Server kiểm tra lại từng dòng và hệ số trước khi ghi. Commit dùng transaction serializable, khóa ghi chung với danh mục, kiểm tra key và payload, lưu kết quả replay cùng audit và dữ liệu nghiệp vụ. Màn hình tra cứu trạng thái lô khi kết quả ghi chưa xác định.

T08 dùng `/documents?docType=purchase` cho danh sách, `POST /documents` và `PATCH /documents/{id}` cho nháp, `POST /documents/{id}/post` cho ghi sổ theo `PurchasePost`. Thanh toán nháp gắn với chứng từ qua Payment, khi ghi sổ tạo ledger kho, AP, quỹ, audit và kết quả idempotency trong một transaction. Server tính tiền và lưu chiết khấu thành số tiền; schema hiện không lưu tỷ lệ phần trăm ban đầu khi mở lại nháp. Giá vốn nội bộ không nằm trong DTO mua hàng.

Danh mục dùng store cấu hình duy nhất ở server. API yêu cầu `CatalogRead` để đọc và `CatalogWrite` cho lệnh ghi. `LastPurchasePrice` là giá nhập gần nhất theo BR-04, chỉ trả cho người có `CostRead`. Giá vốn đến từ nghiệp vụ sổ kho. Server dùng `Vietnamese_100_CI_AS` để tìm mã/tên và kiểm tra trùng mã/barcode giữa các bản ghi, đồng thời dựa vào ràng buộc duy nhất của schema. Danh mục giữ khóa ngoại, cập nhật trạng thái thay xóa và ghi audit cùng transaction. Kho mặc định sử dụng `Stores.DefaultWarehouseId`. Quỹ tiền mặt và chuyển khoản là hai phương thức trong schema hiện hữu.

## 5. Xử lý đồng thời và transaction

- Lệnh ghi danh mục dùng cùng khóa SQL theo transaction với cập nhật thiết lập cửa hàng để giữ thứ tự truy cập store, user và audit. Ràng buộc unique và rowversion vẫn kiểm tra bản ghi trước khi commit.
- Một request post/void giữ transaction DB xuyên suốt số chứng từ, idempotency, tài liệu, ledger, allocations và projections. Server phát số từ counter theo docType/năm trong transaction; duplicate key DB là hàng rào cuối. Transaction đủ ngắn; không gọi máy in hoặc external I/O trong transaction.
- Dùng SQL Server row lock/update lock trên các dòng stock balance theo thứ tự (warehouseId, productId), đọc và kiểm tra số dư dưới lock, cập nhật condition `QuantityBase >= required`, tính giá vốn dưới cùng lock. Tạo dòng balance thiếu dưới ràng buộc unique; xử lý race bằng retry transaction có giới hạn. Khóa các dòng payable/receivable và cash account theo thứ tự ổn định; kiểm tra amount và business date. Tính toán giá vốn tập trung. Không dùng SELECT tự do rồi ghi số dư cũ.
- RowVersion cho stale draft/catalog/projection; nếu xung đột trả 409, UI tải lại và yêu cầu quyết định. Deadlock/transient failure retry toàn transaction với cùng key; unique constraint và lưu request hash/result cùng transaction. Không retry vô hạn.
- Ledger chỉ thêm phát sinh; reversal tham chiếu nguồn. Cùng kỳ/bộ lọc phải đọc transaction nhất quán (snapshot hoặc truy vấn tổng hợp nhất quán). Báo cáo dùng sổ, không suy ra doanh thu từ tiền thu.
- Hành vi khi lỗi giữa các bước: rollback, log traceId, không hiện thành công. In thất bại sau commit chỉ cho in lại từ snapshot, không lập chứng từ mới.

## 6. Authentication, quyền và dữ liệu nhạy cảm

Dùng cơ chế ASP.NET Core Identity/password hashing chuẩn hoặc thư viện tương đương, refresh token ngẫu nhiên có hash trong DB, access token sống ngắn (đề xuất 15 phút), refresh hết hạn và quay vòng khi dùng (đề xuất 8h một ca, kiểm chứng). Đăng nhập sai nhiều lần rate-limit/lockout theo tài khoản và nguồn phù hợp; thông báo chung, admin reset mật khẩu, đổi mật khẩu ban đầu bắt buộc. Không có mật khẩu admin mặc định công khai. Kiểm tra trạng thái user/permission version ở mỗi yêu cầu nhạy cảm, revoke phiên khi vô hiệu/đổi quyền. Chỉ giữ token trong bộ nhớ máy khách hoặc Windows credential storage nếu cần, mặc định không lưu mật khẩu. Không ghi token vào log.

| Nhóm quyền | Admin | Cashier | Warehouse |
|---|---|---|---|
| CatalogRead | Có | Có | Có |
| CatalogWrite, OpeningPost | Có | Không | Không |
| SalePost, SaleReturnPost | Có | Có (trả trong phạm vi được cấp) | Không |
| PurchasePost, PurchaseReturnPost | Có | Không | Có |
| CashReceiptPost | Có | Có với phân bổ bán hàng | Không |
| CashExpensePost | Có | Không | Không |
| InventoryRead, InventoryCountDraft | Có | Chỉ đọc số lượng | Có |
| InventoryAdjustPost, VoidDocument | Có | Không | Không |
| DebtReadAll, CashReport, ProfitReport, CostRead | Có | Không (chỉ số nợ cần cho giao dịch được phép) | Không |
| UserAdmin, BackupManage, AuditRead, SettingsWrite | Có | Không | Không |

Server enforce permission ở endpoint và service, hạn chế trường giá vốn trong DTO, không cho client lựa chọn userId ghi sổ, quyền không được tự cấp. Cấu hình tài khoản DB riêng quyền tối thiểu; quản lý migration bằng tài khoản khác; giới hạn quyền đọc backup. Log có traceId, userId và error code; tránh PII không cần thiết.

T04 cấp JWT access token tối đa 15 phút và refresh token có thời hạn tuyệt đối 8 giờ. Refresh tạo phiên mới và thu hồi phiên cũ trong một transaction. API kiểm tra phiên, trạng thái tài khoản và `SecurityVersion`, rồi lấy quyền từ SQL Server. Đăng nhập sai 5 lần khóa đăng nhập 15 phút. Login, refresh và đổi mật khẩu có giới hạn 30 yêu cầu mỗi phút theo địa chỉ nguồn. Tài khoản buộc đổi mật khẩu chỉ dùng phiên để đổi mật khẩu hoặc đăng xuất cho tới khi hoàn tất. API audit chỉ đọc với `AuditRead`.

CLI `--bootstrap-admin` chạy trên máy chủ, lấy mật khẩu do người vận hành cung cấp và tạo Admin đầu tiên trong transaction. Quy trình dùng seed `Admin`, `Cashier`, `Warehouse` và 21 quyền hiện hữu. Các yêu cầu nghiệp vụ và xác thực qua HTTPS. Health có thể chạy trên HTTP loopback để phục vụ kiểm tra tiến trình cục bộ. [Xác minh JWT Bearer trong ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core/security/authentication/configure-jwt-bearer-authentication?view=aspnetcore-10.0)

T05 dùng `GET /api/v1/auth/me` để dựng MainForm theo quyền mà API vừa đọc từ DB. Điều hướng trên Desktop dùng mã quyền. Các policy API quản trị vẫn kiểm tra riêng. API đổi mật khẩu giữ HTTP 401 cho mật khẩu hiện tại sai và bổ sung `invalid_current_password` để Desktop phân biệt với phiên đã mất hiệu lực.

Desktop giữ token trong bộ nhớ của phiên. Mỗi phiên đồng bộ refresh và chỉ dùng lại token mới sau khi refresh thành công. Client có thể thử lại thao tác đọc hồ sơ sau khi làm mới phiên. Đổi mật khẩu và đăng xuất là các yêu cầu riêng, không tự gửi lại khi lỗi. Desktop gọi `ready` định kỳ theo chu kỳ tuần tự, dùng `live` để xác định API còn hoạt động khi `ready` lỗi. Trạng thái xác thực và trạng thái mạng được xử lý riêng.

## 7. Vận hành

- Dev/test/prod cấu hình riêng, migration versioned; chạy test DB SQL Server rồi sao lưu và thử nâng cấp trên bản copy trước khi deploy DB thật.
- ASP.NET Core Windows Service khởi động tự động khi server reboot; dùng account dịch vụ ít quyền. `/health/live` kiểm tra API. `/health/ready` kiểm tra SQL Server và trả 503 nếu kết nối chưa sẵn sàng. Phiên TLS từ API đến SQL Server xác minh chứng chỉ máy chủ. [Hướng dẫn cấu hình TLS SQL Server](README.md#cấu-hình-chứng-chỉ-sql-server)
- Backup ngày vào ổ khác, copy sang thiết bị bảo vệ/offsite nếu được phép; mục tiêu ít nhất 7 bản ngày và 4 bản tuần (đề xuất, điều chỉnh dung lượng); backup thất bại cảnh báo. Verify/restore thực tế định kỳ; không coi chỉ có file backup là phục hồi thành công.
- Restore trong chế độ bảo trì, dừng ghi, xác minh backup/schema, backup trạng thái trước restore, restore ra DB thử, đối chiếu ledger/số dư, chỉ chuyển DB sản xuất khi được phép. Tài liệu hóa RPO/RTO thực đo.
- Update server và client theo API version, backup trước migration; kiểm tra phiên bản client tương thích, rollback ứng dụng khi DB vẫn tương thích, nếu không lập phương án khôi phục dữ liệu có kiểm soát. Chứng từ đã lưu không được in hoặc tái tạo lặp khi mạng lỗi.

Nghiệm thu kỹ thuật theo TEST_PLAN.md và ROADMAP G3–G5. Xem TASKS.md để biết kết quả kiểm thử và trạng thái triển khai đã xác minh.

T05 dùng `Microsoft.Extensions.Hosting.WindowsServices` phiên bản 10.0.16 để tích hợp vòng đời SCM trên Windows, phù hợp bản vá .NET của solution. Môi trường `Deployment` nạp cấu hình bảo vệ bằng ACL ngoài thư mục publish, yêu cầu hostname cho phép tường minh và HTTPS cho endpoint Kestrel. Vận hành và rollback theo [hướng dẫn publish và Windows Service](README.md#publish-và-chuẩn-bị-windows-service). [Gói WindowsServices và giấy phép MIT](https://www.nuget.org/packages/Microsoft.Extensions.Hosting.WindowsServices/10.0.16)

T05.2 giữ hai phép kiểm triển khai riêng. Probe loopback chạy bản publish với chứng chỉ tạm và chỉ chấp nhận đích database fixture. Nghiệm thu SCM dùng `SalesManagementApi` trên máy test có firewall Private đang hoạt động, giới hạn chương trình, IP server và địa chỉ PC thử. Kết quả LAN và truy cập SQL cần thu từ PC thứ hai. Các script thao tác service chỉ quản lý tài nguyên test đã định danh. [Hướng dẫn T05.2](README.md#t052--phép-thử-https-và-windows-service-trên-máy-test)

### T08 · Chi tiết triển khai và giới hạn (21/12/2026)

- `GET /api/v1/documents/{id}`, danh sách chỉ lọc loại mua, `POST/PATCH /api/v1/documents` (PATCH có id) và `POST /api/v1/documents/{id}/post` yêu cầu PurchasePost. ID actor lấy từ claim; server kiểm store, supplier, kho, product, unit, số lượng và quyền. DTO không trả CostAmount/CostUnitSnapshot.
- Draft lưu Payment Purpose=PurchasePayment nếu Paid>0, không ghi ledger. Khi post, PostingTransaction bắt đầu Serializable, lấy khóa ghi chung với opening/import, kiểm hash key và rowversion, revalidate danh mục và tiền, cập nhật stock Q/V, LastPurchasePrice theo sum net/sum lượng cơ sở mỗi hàng (không ghi đè bằng chứng từ có ngày cũ hơn lần mua đã post), tạo AP chỉ bằng Total-Paid, cập nhật quỹ, reserve MH/PC, snapshot, ledger và audit, ghi idempotency result rồi commit. Tiền trả tại post liên kết Payment.SourceDocumentId, không đối trừ AP cũ và không tạo allocation cho phần đã thanh toán ngay; SettleAP độc lập thuộc nhiệm vụ sau.
- Chiết khấu một chế độ; VND nguyên đồng, phân bổ phần dư lớn nhất theo gross, hòa ưu tiên LineNo. Lưu số tiền; tỷ lệ tương đương UI là tỷ lệ tính lại từ subtotal và số CK, làm tròn 2 chữ số. Quyết định giữ số tiền sau lưu vì schema không lưu % gốc; xác nhận yêu cầu giữ % với chủ dự án nếu cần, không tự thêm cột.
- Hiện trạng build/publish đạt, WinForms HTTP fixture đạt một phần; SQL và HTTPS loopback chưa có nghiệm thu thực tế mới (xem TEST_PLAN). Không sửa schema baseline.

### T08-VERIFY · chẩn đoán môi trường (21/12/2026)

Giữ thiết kế T08 không đổi. SQL TCP tới `TUAN-VI\MSI` có kết nối nhưng Schannel không lấy được credential (ODBC 0x8009030E); chưa xác minh TLS/login/schema. Bản publish Deployment chỉ chạy loopback khi thử. PFX tạm mặc định nhập khóa thất bại 0x80090010; khi dùng chứng chỉ localhost hiện hữu từ CurrentUser/My không bỏ xác minh, Kestrel khởi động và bind thành công nhưng client curl cùng lỗi Schannel 0x8009030E. Đây là bằng chứng khác với lỗi mã nghiệp vụ; EventLog access denied chỉ là lỗi ghi log kèm theo. Không sửa logging mặc định, trust/TLS, quyền, hoặc cấu hình SQL. Cấu hình `Logging__EventLog__LogLevel__Default=None` chỉ được thử trong tiến trình probe/test. Chưa kiểm chứng từ tiến trình Windows ngoài sandbox; xem hướng dẫn T08-VERIFY trong README.

**Bổ sung bằng chứng Windows trực tiếp (21/12/2026):** SQL TCP/TLS xác minh TRUE/NTLM trên các fixture riêng; Auth 3/3, Purchasing SQL 16/16, full regression 100/100. Lỗi Schannel trước đó chỉ quan sát trong phiên sandbox; không tái diễn ở lượt Windows trực tiếp này. API nghiệp vụ đã đạt theo integration test SQL thật, không đồng nghĩa HTTPS wire publish đã được nghiệm thu. Còn probe publish qua HTTPS loopback/đăng nhập và Desktop thực, cùng assert counter rollback trực tiếp. Không đổi thiết kế transaction hoặc schema.

**Bổ sung HTTPS publish (21/12/2026):** probe trên Windows trực tiếp do chủ dự án thực hiện đạt 4/4: health live/ready với SQL fixture T07, từ chối CA không tin cậy và hostname sai SAN. Dùng trust rõ ràng cho CA tạm trong probe; không bỏ xác minh TLS. Chưa xác minh đăng nhập và luồng mua trên publish, không đồng nhất test TestServer với HTTPS thực.

**Cập nhật 21/12/2026:** regression 100/100 sau thêm assert counter rollback và sửa cô lập fixture/phân trang audit. Bản publish không đổi. Script Desktop mới guard fixture Auth QA có mật khẩu biết trước, chỉ bind HTTPS loopback và chỉ mở Desktop sau health qua trust mặc định; chưa chạy thực. Không sửa transaction logic.

**Cập nhật Desktop publish thực (21/12/2026):** WinForms qua HTTPS localhost:57770 với fixture Auth QA: login, danh sách, tạo/mở nháp, post, tra cứu Posted đều đạt happy path. Server trả số MH-2026-000002, PC-2026-000001, tổng 500.000 đ, trả 200.000 đ, AP 300.000 đ. Đối chiếu UI đầu kỳ sau post thấy stock 20/900.000 đ và quỹ 800.000 đ. Cùng với TRX 100/100 mới, đây là bằng chứng riêng cho đường truyền HTTPS publish và nghiệp vụ SQL; vẫn cần UI lỗi/timeout/CK/DPI thực. Không đổi API hoặc transaction.

**T08-UI-FINAL (21/12/2026):** Không đổi API production/transaction/schema. Desktop DataGridView dùng giá trị unit ID long, options từng sản phẩm/hệ số; preview SL cơ sở, server vẫn xác thực và tính chính thức. Posted render unit snapshot, không danh mục mutable. Guard UI khi create draft response unknown theo phiên; không tự gửi lại, yêu cầu đối chiếu trước khi bắt đầu phiên mới. Post key giữ nguyên theo document ID. AuthSqlFact mới dùng JWT thật qua TestServer và SQL fixture, không thay cho kiểm HTTPS vật lý; endpoint phiếu chi độc lập T11. Kết quả mới: build sạch, UI HTTP fixture 5/5, Desktop publish đạt; chờ regression SQL và nghiệm thu vật lý mới.


**Cập nhật 22/12/2026:** regression SQL thật 103/103 đã kiểm XML, Auth 4/4 và Purchase 16/16. JWT thật xác nhận policy PurchasePost cho Admin/Warehouse, chặn Cashier, Warehouse không CashExpensePost, actor phiên xác thực và revoke token; không lộ giá vốn qua DTO. TST-05/10/29 và transaction/idempotency/rollback counter đạt. Không đổi API/schema/ma trận quyền trong T08-UI-FINAL. Endpoint phiếu chi độc lập thuộc T11. Chờ nghiệm thu UI vật lý bản Desktop mới.


**T08 FINAL ACCEPTANCE (22/12/2026):** owner xác nhận thao tác vật lý dropdown Chai/Thùng, quy đổi 2 → 20, CK%10 → 450.000, Tab/Shift+Tab/Enter và tooltip đầy đủ. Không thay binding, API, transaction, DB schema, TLS hoặc ma trận quyền. Regression SQL/JWT 103/103 vẫn hiệu lực; ca mới cần đối chiếu thực tế trước/sau trên fixture Auth QA với helper SQL chỉ đọc có guard TLS/identity, số dư, ledger từng nguồn, audit actor, idempotency ResultRef, counter MH/PC và các counter còn lại. Kiểm lookup không gửi lại POST đã thành công. Helper không phải đường nghiệp vụ; không ghi trực tiếp SQL, không truy xuất secret. Ca UI 401/timeout chỉ test tài khoản/process QA cô lập, không hạ TLS/firewall hoặc dừng SQL; vẫn NOT RUN. 5 PNG/JSON và DPI thực pending (README I/TEST_PLAN 13). T08 IN PROGRESS, T07-B BLOCKED tới tích hợp T09; không triển khai T09.

**Đối chiếu nghiệm thu T08 ngày 22/12/2026.** Fixture `SalesManagement_T04_AUTH_20261221203207642` xác nhận ID 16, `MH-2026-000011`, `PC-2026-000002` qua năm snapshot SQL. Ledger, audit, idempotency, bộ đếm và số dư giữ nguyên giữa posted, lookup và recovered. Chủ dự án xác nhận Desktop phục hồi tra cứu qua HTTPS sau timeout. Nháp #15 là ca UI riêng. Kết quả và đường dẫn ở [TEST_PLAN.md](TEST_PLAN.md#14-t08--đối-chiếu-nghiệm-thu-ngày-22122026).

Khi Admin vô hiệu hóa tài khoản QA, API cập nhật SecurityVersion và thu hồi các phiên của đúng tài khoản. Xác thực JWT kiểm tra tài khoản và phiên qua DB ở mỗi request được bảo vệ, nên request tiếp theo dự kiến trả 401 dù access token còn hạn. Desktop thử refresh một lần. Refresh của phiên đã thu hồi dự kiến trả 401, Desktop xóa phiên và mở LoginForm. Chủ dự án xác nhận Desktop quay về LoginForm và phục hồi tra cứu trong ca QA ID 20 ngày 23/12/2026. Hết hạn tự nhiên **NOT RUN**.

**Probe HTTP bổ sung T08.** Script PowerShell xác minh API publish loopback và fixture SQL QA trước thao tác ghi. Probe dùng tài khoản Warehouse riêng, kiểm tra access token còn hạn và đo HTTP sau khi Admin vô hiệu hóa tài khoản. Đối chiếu SQL trước/sau bảo vệ chứng từ, số dư, ledger và bộ đếm. Ca Desktop ngày 23/12 đã đủ ba ảnh gốc. Probe QA ID 22 là bằng chứng lịch sử. Lượt HTTP/SQL QA ID 23 độc lập ghi hai phản hồi 401 cho access token và refresh token còn hạn, Admin tiếp tục hoạt động, 13/13 bảng SQL giữ nguyên số dòng và SHA-256. T08 **DONE**. [Ma trận nghiệm thu](TEST_PLAN.md#17-t08--nghiệm-thu-cuối-ngày-23122026).

### T09 · Backend bán hàng

API mua và bán dùng chung route chứng từ. Danh sách và tạo nháp chọn luồng bán bằng `docType=sale`. Chi tiết, sửa và ghi sổ xác định loại của chứng từ theo cửa hàng rồi kiểm tra `SalePost` hoặc `PurchasePost`. DTO bán chỉ trả chi phí dòng cho phiên có `CostRead`, kể cả khi phát lại kết quả idempotency. Endpoint tồn khả dụng dùng `SalePost` và trả số lượng cơ sở cùng thời điểm đọc.

Backend dùng transaction ghi hiện hành cho nghiệp vụ đầu kỳ, mua và bán. Trong transaction, khóa ghi và rowversion bảo vệ nháp và số dư. Server gộp lượng theo kho và sản phẩm, tính chiết khấu và giá vốn nguyên đồng với phân bổ phần dư theo thứ tự dòng, cập nhật chứng từ, stock/AR/quỹ, ledger, audit, bộ đếm BH/PT và idempotency. Khi lượng tồn về 0, toàn bộ giá trị còn lại đi vào giá vốn. Tiền thu tạo Payment liên kết với hóa đơn, khách lẻ phải trả đủ. Schema và ma trận quyền hiện hành đáp ứng các luồng này.

T07-B đạt tích hợp đầu kỳ–mua–bán qua API JWT và SQL Server thật. Đối chiếu stock, AP, AR và quỹ đạt, gồm từ chối preview đầu kỳ AR/quỹ stale sau bán. [Báo cáo backend](artifacts/test-results/t09-backend-acceptance-20261223.md), [TRX T09](artifacts/test-results/t09-sales-sql-20261223_142027_787_644204be813c4167951907e11c6fdf7f.trx) và [TRX hồi quy](artifacts/test-results/t09-regression-sql-20261223_141650_239.trx).

### T09 · Desktop UI-06

Bán hàng dùng cùng `SalePost` cho menu, xem, lập, sửa và ghi sổ, theo policy của API chứng từ. WinForms tái sử dụng transport xác thực, cơ chế phục hồi phiên và các thành phần định dạng/lookup của T08. `GET /api/v1/documents/sale-customer-debt?partnerId=…` bổ sung truy vấn chỉ đọc để đáp ứng quy tắc hiển thị nợ cũ ở BR-08. API kiểm một khách đang hoạt động trong cửa hàng hiện tại, trả tổng AR và thời điểm đọc. Preview dự kiến cộng khoản chưa thu của hóa đơn vào số nợ đọc được. Posted dùng số tiền chính thức của hóa đơn và hiện nợ lịch sử là chưa có snapshot.

Luồng ghi sổ dùng cùng expected version và idempotency key khi thử lại. Sau mất phản hồi, Desktop khóa lập hóa đơn mới và tra cứu bản ghi trước khi cho phép thử lại. Trạng thái chờ được giữ trong tiến trình qua đăng nhập lại theo máy chủ, cửa hàng và tài khoản. Mã giao dịch tái lập được cho cùng hóa đơn và phiên bản. Backend vẫn kiểm quyền, tồn, tiền, rowversion và giao dịch khi post. [Hướng dẫn nghiệm thu Windows](scripts/T09-DESKTOP-QA.md).

### T10-A · Backend trả hàng

Backend T10-A **DONE** theo [biên bản closeout Windows và SQL](artifacts/test-results/t10-a-closeout-20261226.md).

`/api/v1/documents/returns/{sale|purchase}` phục vụ danh sách trả hàng và tạo nháp. `GET originals` và `GET originals/{id}` tra chứng từ gốc Posted, lượng còn trả theo đơn vị cơ sở và số dư theo khoản gốc. `GET/PATCH {id}` xem và lưu nháp. `POST {id}/post` nhận phiên bản nháp, khóa idempotency và, khi có tiền, tài khoản quỹ cùng số tiền xác nhận. Server đọc lại lượng còn trả, giá trị lịch sử, công nợ và tồn dưới khóa ghi dùng chung. Nếu phân bổ giá trị nháp đã đổi, API trả 409 để lưu lại nháp trước khi ghi sổ.

Ghi sổ tái sử dụng transaction Serializable, khóa dùng chung của các nghiệp vụ ghi, rowversion, ledger, projection, `DocumentCounters` và audit. Tệp SQL baseline hiện hỗ trợ các loại chứng từ trả hàng, liên kết nguồn, phiếu hoàn tiền và movement tương ứng. Kiểu bán trả dùng TBH và phiếu PC khi chi hoàn. Kiểu mua trả dùng TMH và phiếu PT khi nhận hoàn. Transaction cập nhật số dư, ledger, số chứng từ, audit và receipt idempotency cùng nhau. Actor lấy từ JWT. Quyền trả hàng theo loại chứng từ, cộng `CashExpensePost` khi chi hoàn hoặc `CashReceiptPost` khi nhận tiền.

View `vw_SalesProfitMovements` đã lấy âm net và giá vốn của TBH tại ngày trả. Với TMH, net gốc và giá vốn xuất theo bình quân hiện hành được lưu trên từng dòng. DTO có quyền `CostRead` nhận phần chênh lệch riêng `purchaseCostVariance` bằng net trừ giá vốn xuất. TMH không đi vào view doanh thu bán. Giá vốn và chênh lệch được lọc khi trả phản hồi, gồm cả replay. [Quy tắc BR-06/07](BUSINESS_RULES.md#br-06-trả-hàng-bán).

### T10-B · Desktop UI-08

Danh sách trả hàng hỗ trợ `search`, `status`, `fromDate`, `toDate`, `page` và `pageSize`. `POST .../returns/{kind}/preview` nhận cùng dữ liệu với lưu nháp. Endpoint chỉ đọc và tái sử dụng chuẩn bị dòng, phân bổ lịch sử và đọc số dư gốc từ API lưu nháp. Phản hồi tách tổng, số nợ còn trên gốc, phần đối trừ và số tiền phải thu hoặc chi. Máy chủ kiểm lại trong transaction ghi sổ. Giao diện dùng phiên xác thực hiện hành và đưa người dùng về luồng đăng nhập chung khi hết phiên.

Khi người dùng xác nhận ghi sổ, Desktop giữ ID, phiên bản, tài khoản quỹ, số tiền xác nhận và key của yêu cầu. Sau lỗi chưa rõ kết quả, Desktop tra cứu chính ID này. Chỉ cho gửi lại cùng key và payload khi đã đọc được đúng phiên bản nháp. Dữ liệu Posted hiển thị chỉ đọc.

### T11-A · Thu chi và công nợ

`/api/v1/payments` quản lý phiếu độc lập với `purpose` là 1 SettleAR, 2 SettleAP, 3 OtherIncome hoặc 4 OtherExpense. Server suy ra chiều từ mục đích và lưu diễn giải vào `note`, bắt buộc với thu chi khác. Danh sách và chi tiết chỉ truy cập phiếu độc lập trong phạm vi được phép. Sổ quỹ vẫn đọc các bút toán từ phiếu gắn hóa đơn qua liên kết nguồn.

Tạo và sửa nháp lưu `Payment` và lựa chọn phân bổ. Sửa gửi `expectedVersion` Base64 và giữ nguyên mục đích của nháp. Mỗi khoản xuất hiện tối đa một lần, chỉ nhận số nguyên đồng dương và toàn bộ phân bổ phải bằng số tiền. Gợi ý FIFO chỉ đọc khoản còn dư theo chiều, đối tác và ngày có thể ghi, sắp theo ngày phát sinh rồi ID. Người dùng truyền lựa chọn đã xác nhận vào nháp.

Ghi sổ dùng transaction Serializable và khóa ghi chung T07–T10. Server đọc lại quyền thao tác, nháp và phân bổ theo đối tượng, kiểm phiên bản, ngày cuối theo khoản/quỹ và số dư. Transaction cập nhật phiếu, khoản nợ, sổ nợ, quỹ, sổ quỹ, audit và cấp số PT/PC bằng counter hiện có. Receipt idempotency cùng transaction dùng `payment.post`, giữ đúng kết quả khi cùng key, phiếu và phiên bản. Payload khác cùng key trả 409. Phiếu Posted bất biến.

`CashReceiptPost` cho phép Cashier thu khoản AR phát sinh từ bán hàng. Thu chi khác, thanh toán AP và phân bổ nợ đầu kỳ theo phạm vi Admin với quyền thu/chi tương ứng. Báo cáo dùng `DebtReadAll` hoặc `CashReport` và lấy số đầu kỳ, tăng, giảm, cuối kỳ từ ledger trong cùng phạm vi lọc. Các API sổ nhận khoảng ngày inclusive, phân trang, cung cấp ID nguồn để tra cứu. Sổ nợ chi tiết bắt buộc chỉ rõ `direction` là 1 AR hoặc 2 AP. Tổng hợp công nợ trả từng dòng riêng theo đối tác và chiều. Khi lọc sổ quỹ theo mục đích, đối tác hoặc diễn giải, tổng phản ánh các dòng khớp bộ lọc.

### T11-B · Desktop UI-09/10/11

MainForm mở danh sách phiếu và sổ theo quyền của phiên. Sổ phải thu và phải trả gửi chiều cố định tới API. Sổ quỹ lấy tổng từ ledger của toàn bộ phạm vi lọc và ghi rõ phạm vi khi lọc theo mục đích, đối tác hoặc diễn giải. Tra cứu nguồn sử dụng quyền đọc chứng từ tương ứng. Với nguồn đầu kỳ hoặc bút toán đảo chưa có API chi tiết, giao diện hiển thị ID tham chiếu.

Editor gọi API khoản nợ còn dư và chỉ áp dụng FIFO theo thao tác của người dùng. Ghi sổ dùng phiên bản nháp và key đã xác nhận. Khi mất phản hồi, trạng thái trong phiên đăng nhập giữ tham chiếu theo máy chủ, cửa hàng và người dùng để tra cứu trước khi thử lại. Việc tạo nháp có kết quả chưa xác định cần đối chiếu trên danh sách trước khi tạo phiếu mới.
