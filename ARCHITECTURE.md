# Kiến trúc kỹ thuật

SM-ARC | v0.1.0 | 17/12/2026 | Baseline đề xuất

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
| /payments | GET/POST nháp thu/chi (allocations tùy loại) |
| /payments/{id}/post, /payments/{id}/void | POST; như chứng từ |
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
