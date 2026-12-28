# Danh sách nhiệm vụ triển khai dành cho Codex

SM-TASKS | v0.1.0 | Cập nhật T11-B ngày 28/12/2026

## 1. Sử dụng backlog

Chọn nhiệm vụ theo phụ thuộc, mỗi nhiệm vụ gồm kết quả, trace/test và tiêu chí hoàn thành. Trạng thái: TODO / IN PROGRESS / BLOCKED / DONE. DONE chỉ khi kiểm chứng theo AGENTS.md; có thể tách nhiệm vụ con. Khi cần Windows/LAN thật và chưa có, ghi rõ kiểm thử pending, tiếp tục nhiệm vụ độc lập. Không đánh dấu DONE chỉ vì đã sinh mã.

## 2. Backlog MVP

| ID | Gate | Nhiệm vụ / sản phẩm đầu ra | Phụ thuộc | Trace và nghiệm thu | Trạng thái |
|---|---|---|---|---|---|
| T01 | G0 | Baseline 10 tài liệu; kiểm tra repo, thiết bị/OS, SDK, DB, số PC, import; ghi quyết định còn mở | — | Đã kiểm kê môi trường dev và ghi các quyết định còn mở | DONE |
| T02 | G1 | Solution 6 project, cấu hình .NET, DI, health, pipeline build/test, .gitignore, logging và mẫu API contract | T01 | Release build sạch, smoke API đạt, cấu hình và lệnh chạy đã ghi trong README | DONE |
| T03 | G1 | Model Core, Infrastructure, constraints/index, baseline SQL-first, seed test, ledger/projection, idempotency, counters | T02 | Catalog hiện hữu và database test đạt qua TLS. Bootstrap, seed, các ràng buộc nền tảng và diễn tập rollback đạt trên SQL Server test riêng | DONE |
| T04 | G1 | Auth, 3 roles, permission, token refresh/revoke, audit, user/settings API và UI login | T02/T03 | FR-01, FR-17 phạm vi T04, TST-01/15/16 phạm vi T04, API trên SQL Server và WinForms qua HTTPS đã kiểm chứng | DONE |
| T05 | G1 | Nền tảng WinForms và nghiệm thu môi trường triển khai | T02/T04 | T05-A và T05-B đều đạt | IN PROGRESS |
| T05-A | G1 | MainForm, LoginForm, điều hướng, phân quyền, phiên, REST client, mất/khôi phục kết nối, publish và kiểm thử | T02/T04 | UI-01/02, 1366×768 ở DPI 100%, HTTPS loopback và hồi quy | DONE |
| T05-B | G1 | DPI thực 125%/150%, Windows Service dưới SCM và tự khởi động, HTTPS LAN hai PC, cô lập cổng SQL, firewall, restart/rollback | T05-A | NFR-06/07, TST-22/25 trên môi trường triển khai | BLOCKED |
| T06 | G2 | Catalog hàng/đơn vị/quy đổi/barcode, đối tác, kho/quỹ; list/search/paging và UI | T03/T04/T05-A | FR-02/03/04 phần danh mục, UI-03/04/05, TST-02/03 phần danh mục | DONE |
| T07 | G2 | Import preview/commit CSV/Excel và opening stock/AR/AP/cash, đối chiếu, template file | T03/T06 | T07-A và T07-B đều đạt | DONE |
| T07-A | G2 | Nền tảng import và ghi sổ đầu kỳ, ledger, idempotency và quyền | T03/T06 | FR-04/20, BR-03, TST-04/31 phần độc lập | DONE |
| T07-B | G2 | Nghiệm thu đầu kỳ chồng nghiệp vụ mua/bán qua luồng API | T07-A/T08/T09 | TST-04 tích hợp nghiệp vụ | DONE |
| T08 | G2 | Lệnh post mua và thanh toán; draft/posted; cost bình quân, stock/cash/AP atomic, UI mua | T06/T07-A | FR-06/09/10 phần mua, BR-01/02/04/10/13, TST-05/10/29 | DONE |
| T09 | G2 | Lệnh post bán; discount, multi-unit, stock/cost/AR/cash atomic, customer retail, idempotency, UI bán/check kho | T08 | FR-05/09, BR-01/05/13, TST-06–10/27/28; test concurrent thật và UI-06 publish | DONE |
| T10 | G3 | Trả bán/trả mua theo gốc, lượng còn trả, cost chính xác, đối trừ/refund, màn hình UI-08 | T08/T09 | FR-07/08, BR-06/07, TST-11/12/29 | DONE |
| T10-A | G3 | API và ghi sổ trả hàng bán, trả hàng mua | T08/T09/T07-B | TST-11/12/29, JWT, đồng thời, rollback và replay trên SQL TCP/TLS | DONE |
| T10-B | G3 | Desktop UI-08, publish Windows và nghiệm thu vật lý | T10-A | WinForms STA, HTTPS publish và đối chiếu SQL Server QA | DONE |
| T11 | G3 | Phiếu thu/chi, phân bổ khoản nợ, sổ công nợ/cash, UI-09/10/11 | T08/T09 | FR-10/11/12, BR-08/10, TST-13/29; atomic allocations | IN PROGRESS |
| T11-A | G3 | API phiếu thu/chi, phân bổ, FIFO và sổ công nợ/quỹ | T08/T09/T10 | SQL TCP/TLS, quyền, transaction và idempotency | DONE |
| T11-B | G3 | Desktop UI-09/10/11 | T11-A | STA, thao tác thu chi và tra cứu theo quyền | DONE |
| T11-C | G3 | Desktop E2E và đóng nghiệm thu thu chi | T11-B | Desktop publish, snapshot SQL, hồ sơ closeout | TODO |
| T12 | G3 | Kiểm kê, điều chỉnh, approval, stale check; hủy chứng từ/phiếu và reversal, audit | T09/T10/T11 | FR-09/13/19, BR-09/11, TST-14/17/28 | TODO |
| T13 | G3 | Report stock summary/ledger, sales/purchases, net revenue/cost/gross profit, dashboard, bộ lọc và drill-down | T10/T11/T12 | FR-14/15/16/21, UI-02/10–13; TST-18/21/30 | TODO |
| T14 | G3 | Print preview và print snapshot A4 chứng từ/báo cáo, hiển thị bảng kê, xử lý lỗi máy in/print again | T08/T09/T11/T13 | FR-09/16/17, TST-19/30; test máy in Windows pending nếu thiếu | TODO |
| T15 | G4 | Backup/verify tự động/ngày và thủ công, retention, admin UI, reconciliation report, runbook restore DB thử | T03/T11/T12/T13 | FR-18/19, NFR-04/08, TST-20/26; đo RPO/RTO | TODO |
| T16 | G4 | Security review, concurrency tests, load/performance, UI keyboard/DPI/Vietnamese, regression; fix P0/P1 | T04/T09–T15 | TST-01–31; NFR-01..08; kết quả PASS/FAIL/NOT RUN minh bạch | TODO |
| T17 | G4 | Đóng gói server/client, config HTTPS/firewall, migration/update/rollback checklist, README hướng dẫn | T05-A/T05-B/T15/T16 | TST-22/25 trên 2 PC; rebuild sạch; nghiệm thu deployment | TODO |
| T18 | G5 | Pilot cửa hàng ít nhất 2 tuần, dữ liệu đã được cho phép, đối chiếu hàng ngày, ghi lỗi và quyết định | T17/T05-B | ROADMAP G5; 0 sai lệch, 0 P0/P1, chủ dự án nghiệm thu | TODO |

T06 được triển khai sau T05-A theo thứ tự phát triển có điều kiện. T05-B vẫn là điều kiện bắt buộc trước nghiệm thu triển khai thực tế, T17 và T18. T05 chỉ chuyển sang DONE khi cả hai nhóm đạt.

T10-A, T10-B, T11-A và T11-B đã hoàn tất. T11-C nằm trong backlog. [Biên bản closeout T10](artifacts/test-results/t10-final-closeout-20261228.md), [nghiệm thu T11-B](TEST_PLAN.md#t11-b--kiểm-thử-desktop-ngày-28122026)

T01 đã kiểm tra máy phát triển và bộ công cụ. Số PC cửa hàng, LAN, máy in và nhu cầu nhập dữ liệu WESTSOFT cũ còn mở để xác nhận trước triển khai. T04 cần phần Settings tối thiểu. T06 hoàn thiện store/kho. FR-17 in/cấu hình thuộc T14/T17. FR-19 audit cốt lõi phát triển xuyên suốt, reconciliation thuộc T15.

## 3. Backlog sau MVP

| ID | Phiên bản | Nội dung | Điều kiện |
|---|---|---|---|
| T19 | V1.1 | Chuyển kho có movement kép, kiểm tra kho nguồn, giá trị bảo toàn | G5 + đặc tả |
| T20 | V1.1 | Hạn nợ/quá hạn, thông báo nợ, diễn giải/chi phí, khóa sổ | G5 + BR mới |
| T21 | V1.2 | Lô/hạn dùng, serial/bảo hành, variant, barcode chuyên biệt | Xác minh ngành hàng |
| T22 | V1.3 | Kế hoạch, doanh số chuyên sâu, chuyển sổ, báo cáo/xuất dữ liệu | Ưu tiên sử dụng thật |
| T23 | V1.3 | Khảo sát dữ liệu WESTSOFT, import lịch sử nếu khả thi | Có file export hợp lệ và quyền, mapping/test đối chiếu |
| T24 | V2.0 | Nhiều chi nhánh, truy cập từ xa, offline sync, hóa đơn điện tử | Nghiên cứu/kiến trúc riêng, đánh giá pháp lý và bảo mật |

## 4. Nhật ký thực hiện

| Ngày | ID | Kết quả/commit | Kiểm thử và môi trường | Việc còn lại |
|---|---|---|---|---|
| 17/12/2026 | T01 | Tạo baseline 10 tài liệu | Kiểm tra cấu trúc, tham chiếu tệp, chưa có code/test Windows | Xác minh thiết bị, triển khai T02 |
| 19/12/2026 | T01 | Đọc 10 Markdown và hai bản SQL. Đưa SQL v0.1.1 có sửa `[LineNo]` vào workspace. Git 2.45.1 có sẵn, `git status` xác nhận thư mục hiện tại chưa là Git repository. | Windows x64 build 26200, MSI GF63 Thin 11UC, i7-11800H, khoảng 16 GB RAM. SDK hệ thống 9.0.321 gặp `NETSDK1045` với `net10.0`. Đã xác minh SHA-512 và dùng SDK 10.0.405 giải nén tại `%TEMP%`. Visual Studio hiện có 17.14. Dịch vụ `MSSQL$MSI` đang chạy; registry báo SQL Server Developer 16.0.1000.6. | Dùng CLI .NET 10 cho môi trường hiện tại. Visual Studio 18.0 trở lên nếu cần mở và build target .NET 10 trong IDE. Số PC, import dữ liệu cũ, thiết bị cửa hàng chưa xác nhận. |
| 19/12/2026 | T02 | Giữ sáu project sẵn có, nâng lên .NET 10, nối project references theo kiến trúc. Thêm DI, ProblemDetails, health endpoints, logging mặc định và DTO mẫu. Dùng `scripts/verify.ps1` làm pipeline cục bộ. | `dotnet sln SalesManagement.sln list` liệt kê sáu project. `scripts/verify.ps1 -Dotnet <SDK-10.0.405>` chạy restore/build/test Release thành công, 0 warning, 0 error. 7 PASS, 1 SKIP do mặc định không bật catalog SQL. | Chưa cấu hình CI từ xa vì workspace chưa có repository hoặc CI host. Kiểm tra LAN và Windows Service thuộc T05. |
| 19/12/2026 | T03 | EF Core SQL Server 10.0.16, `AppDbContext`, 35 entity và 5 view keyless theo SQL v0.1.1. Mapping nền tảng ledger/projection, idempotency và counters. Chọn baseline SQL-first và script thay đổi có phiên bản. | SQL Server 2022 ScriptDom parse baseline và 5 định nghĩa view, 0 lỗi cú pháp. Đối chiếu tĩnh 366 cột của bảng, 104 FK, 41 chỉ mục, 62 CHECK, 54 default. SQLCMD và ca `SqlServerCatalogTests` bật riêng với `SALESMANAGEMENT_TEST_SQL_CONNECTION` đều lỗi `The certificate chain was issued by an authority that is not trusted`. EF test dừng khi mở kết nối, trước truy vấn. Không áp dụng DDL, DML hoặc seed lên DB hiện hữu. | Cần chứng chỉ máy chủ có chuỗi tin cậy để chạy ca đối chiếu đối tượng/cột qua catalog live. Chưa chạy bootstrap, seed fixture nghiệp vụ và kiểm thử nâng cấp trên SQL Server test riêng. TST-04/10/25 đầy đủ phụ thuộc các luồng import, posting và triển khai về sau. |

Mỗi lần làm xong cập nhật bảng (ngày, ID, kết quả, lệnh build/test, commit nếu có, trạng thái phần chưa kiểm). Quyết định thay đổi baseline cần ghi lý do và tác động lên SRS/BR/DB/API/test. Không tự tạo số đo hoặc trạng thái giả.

### T03 kiểm tra tiếp ngày 19/12/2026

- `ERRORLOG` của `MSSQL16.MSI` xác nhận SQL Server 2022 Developer `16.0.1000.6`, database `SalesManagement` được khởi động và dòng `A self-generated certificate was successfully loaded for encryption.` Registry không có thumbprint được cấu hình. Client dùng Windows Authentication, `Encrypt=True` và `TrustServerCertificate=False`. Chủ dự án yêu cầu giữ nguyên cấu hình và dịch vụ trong lượt này.
- Baseline SQL v0.1.1 giữ nguyên SHA-256 `9666A440523C87344ABA1D7C2F8CA76FFEE029EC605F9ECD4A52B932CB859A75`. ScriptDom T-SQL 2022 parse baseline và 5 thân view với 0 lỗi. Mapping vẫn có đủ 33 tên `UNIQUE` của baseline, gồm 17 alternate key đích FK và 16 unique index trong EF để đơn vị lưu trữ cho phép cập nhật các thuộc tính nháp như `LineNo`. Không thay đổi ràng buộc SQL hiện hữu.
- `scripts/verify.ps1 -Dotnet <SDK-10.0.405> -Configuration Release` restore và build cả solution, 0 cảnh báo, 0 lỗi. `dotnet test` mặc định cho 9 PASS, 1 SKIP. HTTP smoke trên Kestrel qua loopback trả `/health/live` 200 và `/health/ready` 503 khi dùng chuỗi kết nối đã kiểm tra. Máy chưa có chứng chỉ HTTPS dev hợp lệ tại thời điểm kiểm tra, nên smoke qua HTTPS Kestrel chưa chạy.
- Chạy riêng `dotnet test SalesManagement.Tests -c Release --no-build --no-restore --filter FullyQualifiedName~SqlServerCatalogTests` với biến kết nối bật. SQL client vẫn báo `The certificate chain was issued by an authority that is not trusted` trước khi đọc metadata. Test đối chiếu chính xác tập cột của các bảng/view trong model, kèm kiểu, độ dài, precision, scale và nullability của bảng. Constraint/index được đối chiếu tĩnh với baseline và kiểm tra đại diện trong EF, chưa đối chiếu qua catalog live.
- LocalDB cài sẵn là SQL Server 2019 `15.0.4382.1` và đang dừng. Chưa có kết quả bootstrap, seed hoặc thử thay đổi schema trên database SQL Server 2022/2025 riêng với TLS tin cậy. Quy trình và số lượng seed kỳ vọng đã cập nhật trong DATABASE.md. Không chạy script thay đổi nào trên database hiện hữu.
- `git status --short --branch` báo workspace chưa là Git repository. `.gitignore` đã bao gồm build outputs, cấu hình cục bộ và `.pfx`, `.p12`, `.pvk`, `.key`. Kiểm tra `git check-ignore` trong repo tạm xác nhận các mẫu tệp khóa có hiệu lực.

### T03 nghiệm thu ngày 20/12/2026

- Sau khi chủ dự án cài chứng chỉ và khởi động lại `TUAN-VI\MSI`, SQLCMD ODBC với `-E -N`, Windows Authentication và không dùng `-C` kết nối được qua TCP. `sys.dm_exec_connections` xác nhận `encrypt_option=TRUE`. Kestrel trên HTTP loopback với cấu hình SQL `Encrypt=True;TrustServerCertificate=False` trả 200 cho cả `/health/live` và `/health/ready`.
- `scripts/verify.ps1` với SDK 10.0.405 thành công. Restore và build Release có 0 cảnh báo, 0 lỗi. Bộ test chạy với `SALESMANAGEMENT_TEST_SQL_CONNECTION` trỏ vào `SalesManagement` cho 10 PASS, 0 FAIL, 0 SKIP. Đối chiếu đọc-only xác nhận 35 bảng, 5 view, 35 PK, 33 UQ, 104 FK, 62 CHECK, 54 default và 41 chỉ mục ngoài PK/UQ. Tất cả 269 tên ràng buộc và chỉ mục khai báo trong baseline khớp catalog. Các FK có tên do SQL Server sinh đã được tính trong tổng FK.
- Bootstrap baseline v0.1.1 thành công trên database mới `SalesManagement_T03_20261220_001`. Bản tạm được giới hạn vào tên database test và từ chối lần chạy thứ hai trước khi tạo bảng. Baseline trong dự án giữ nguyên. `SqlServerCatalogTests` chạy riêng qua TCP trên database test đạt 1/1. Seed có 3 vai trò, 21 quyền, 31 liên kết vai trò–quyền, 15 đơn vị và 0 tài khoản.
- `scripts/verify-sql-baseline.sql` đạt trên database test riêng. Ca thử đối chiếu kho, phải thu, quỹ, kiểm tra CHECK chặn tồn âm, counter khởi tạo, khóa idempotency chặn bản ghi trùng và `rowversion` thay đổi khi cập nhật. Diễn tập thêm cột và ghi dữ liệu được rollback cùng fixture. Database test được giữ lại với seed nền. Trên `SalesManagement` hiện hữu chỉ chạy kiểm tra kết nối và truy vấn catalog đọc-only.
- Nghiệm thu T03 ở mức nền tảng lưu trữ. Kịch bản import, posting và triển khai đầy đủ của TST-04/10/25 vẫn theo các nhiệm vụ tương ứng. T04 giữ `TODO`.

### T04 nghiệm thu ngày 20/12/2026

- `git status --short --branch` xác nhận workspace chưa có repository. Trước khi sửa, đã tạo ZIP mã nguồn `SalesManagement-before-T04-20261220-195231.zip` trong `%TEMP%`, xác nhận đọc được 88 mục và kiểm SHA-256 `9CA53D3A0B4213CB57ECF2FB7F5A820DC935485479B65BB2809531CAC62FEAAF`.
- `scripts/verify.ps1` với SDK 10.0.405 restore và build Release đạt **0 cảnh báo, 0 lỗi**. Bộ test **12 PASS, 0 FAIL, 0 SKIP**, gồm catalog T03 đọc metadata hiện hữu và kiểm thử T04 ghi dữ liệu giả lập trên `SalesManagement_T04_20261220_001`. Đã sửa sai khác độ chính xác timestamp giữa response và SQL `datetime2(3)`, sau đó xác nhận refresh giữ nguyên hạn tuyệt đối.
- FR-01 và TST-01 đã xác minh login đúng/sai, khóa sau 5 lần sai, hết hạn khóa, đổi mật khẩu bắt buộc, đặt lại mật khẩu, vô hiệu tài khoản, hai refresh đồng thời chỉ một thành công, hết hạn access/refresh riêng và thu hồi phiên khi logout hoặc đổi vai trò.
- TST-15/16 ở phạm vi T04 đã xác minh 401/403, ba vai trò và 21 quyền, từ chối vai trò ngoài danh mục, audit dùng ID từ phiên dù request có `userId` khác, và DTO quản trị không chứa hash hoặc phiên bản bảo mật. Audit và cập nhật trạng thái/quyền dùng cùng transaction. Rà soát mã và log test không thấy mật khẩu, access token hoặc refresh token thử xuất hiện trong log.
- CLI bootstrap được chạy trên `SalesManagement_T04_20261220_002`, tạo Admin đầu tiên và từ chối lần chạy tiếp theo. Windows UI Automation trên máy hiện tại xác minh LoginForm có ô mật khẩu che ký tự, chặn URL HTTP, báo lỗi chứng chỉ sai hostname, đăng nhập qua Kestrel HTTPS tin cậy, đổi mật khẩu bắt buộc và đăng xuất. Ca TLS âm riêng từ chối chứng chỉ dev có chuỗi chưa tin cậy. Health live/ready đều trả 200 qua HTTPS. FR-17 ở T04 gồm URL máy khách và API tên, địa chỉ, điện thoại cửa hàng, cùng VND và múi giờ chỉ đọc.
- Hai database T04 được giữ lại với dữ liệu giả lập. Baseline SQL v0.1.1 giữ nguyên SHA-256 `9666A440523C87344ABA1D7C2F8CA76FFEE029EC605F9ECD4A52B932CB859A75`. Trên `SalesManagement` hiện hữu chỉ đọc catalog. Kiểm tra từ hai PC LAN, cổng SQL từ máy khách và DPI nhiều mức chưa chạy. API giá vốn, hủy chứng từ, cấu hình máy in và kho mặc định thuộc các nhiệm vụ sau. T05 giữ `TODO`.

### T05 · MainForm, phiên và kết nối LAN ngày 20/12/2026

- Git đã khởi tạo. Checkpoint `4fee734` lưu trạng thái T04 trước khi đổi mã. Bản sao checkpoint chạy `restore`, `build -c Release --no-restore` và `test -c Release --no-build --no-restore` với .NET SDK 10.0.405. Kết quả T01–T04 là 12 PASS, 0 FAIL, 0 SKIP, 0 lỗi và 0 cảnh báo build.
- `GET /api/v1/auth/me` trả hồ sơ và quyền thực sau khi hoàn tất đổi mật khẩu. Client dùng quyền này cho MainForm, đồng bộ refresh, giữ token trong bộ nhớ và xóa khi đóng phiên. Poll `health/live` rồi `health/ready` tuần tự mỗi 15 giây sau khi xong lượt trước. Chuẩn bị cấu hình Kestrel HTTPS bên ngoài repo và hỗ trợ Windows Service theo [README](README.md#publish-và-chuẩn-bị-windows-service).
- `dotnet restore SalesManagement.sln --disable-parallel -m:1`, `dotnet build SalesManagement.sln -c Release --no-restore -m:1` và `dotnet test SalesManagement.sln -c Release --no-build --no-restore` đạt **33 PASS, 0 FAIL, 0 SKIP, 0 lỗi, 0 cảnh báo**. Hai biến chuỗi kết nối kiểm thử trỏ đến database giả lập `SalesManagement_T04_T05_20261220203524`, SQL Server 2022, xác minh TLS. Database fixture được giữ lại để đối chiếu; schema hiện hữu và tệp `SalesManagement.sql` không đổi.
- WinForms STA thực thi đăng nhập, menu, điều hướng, đăng xuất/thu hồi và mất/khôi phục kết nối với HTTP fixture. Đã ghi năm ảnh từ control WinForms đang chạy. Cửa sổ MainForm 1366×768 kiểm trên màn hình 1920×1080 ở DPI 100%. Publish API và Desktop Windows x64 đã chạy. API gói publish trả `Healthy` cho cả hai endpoint qua HTTPS loopback với chứng chỉ test được tin riêng trong phép thử. Client mặc định từ chối chứng chỉ đó.
- **IN PROGRESS.** Chưa kiểm màn hình vật lý 1366×768, DPI 125%/150%, hai PC LAN, cổng SQL từ máy khách và service thật dưới SCM. Các bước thay đổi service, firewall, chứng chỉ hệ thống và SQL Server cần phê duyệt. T06 giữ `TODO`. [Ma trận nghiệm thu](TEST_PLAN.md#6-nghiệm-thu-t05)

### T05.2 · Kiểm tra thực tế và chuẩn bị triển khai thử

- Bắt đầu từ `136bfd2` với cây làm việc sạch và checkpoint T04 `4fee734`. Windows build 26200, PowerShell 7.7.0, SDK .NET 10.0.405, Desktop và ASP.NET Core runtime 10.0.16, Visual Studio 17.14.38010.16. Xác minh lại SQL Server 2022 Developer 16.0.1000.6 và kết nối TLS vào fixture T05. Hash SHA-256 của baseline SQL giữ nguyên.
- Restore, build Release và test chạy lại toàn solution đạt **36 PASS, 0 FAIL, 0 SKIP, 0 lỗi build, 0 cảnh báo**. Ba ca mới kiểm bố cục WinForms ở vùng logic tương đương ba mức Scale, thao tác Tab, tên dài và các mục thanh trạng thái. Kiểm màn hình 1366×768 và DPI 96 đã đạt, ảnh ghi từ LoginForm và MainForm đang chạy bằng fixture. Lần thử 125% có 1 ca FAIL tại bước kiểm môi trường (`DeviceDpi` và Win32 `GetDpiForWindow` đều trả 96, yêu cầu 120). Chưa kiểm bố cục ở DPI 125% thật và chưa chạy 150% thật.
- Hai gói publish Windows x64 đã dựng lại. `scripts/verify-t05-deployment.ps1` dùng fixture SQL, kiểm tra đầu vào và runtime, dọn chứng chỉ/cấu hình/thư mục tạm, trả bốn kết quả PASS cho liveness, readiness qua HTTPS, trust mặc định và sai hostname. `scripts/manage-t05-test-service.ps1` qua parser, Plan và mô phỏng Install/Remove với `-WhatIf`. Phép thử đã xác minh script HTTPS từ chối tên database nghiệp vụ trước khi kết nối.
- Máy phát triển chưa có service test. Network profile hiện hành Public, firewall Public và Private đều tắt. Listener SQL 1433 và 52246 đang mở trên mọi giao diện, và rule 1433 hiện có cho phép nguồn bất kỳ. Chứng chỉ hiện hữu đã được gán cho SQL. Cần môi trường test với firewall đạt điều kiện, chứng chỉ riêng API và tài khoản service đã chuẩn bị. Chưa có PC thứ hai, chưa đo được khả năng truy cập các cổng SQL từ client. Giữ **IN PROGRESS**. [Quy trình tiếp tục nghiệm thu](README.md#t052--nghiệm-thu-hai-pc-và-màn-hình)

### T05-A / T05-B · Tái kiểm tra ngày 21/12/2026

- Checkpoint trước T06 là `15aa9e7`. Restore/build Release đạt 0 cảnh báo và 0 lỗi. Regression T01–T05 đạt 36 PASS, 0 FAIL, 0 SKIP trên SQL Server fixture qua TLS. Gói API đã publish trả `Healthy` cho liveness/readiness qua HTTPS loopback, từ chối chứng chỉ ngoài trust và hostname ngoài SAN.
- Kiểm lại 1366×768 ở DPI 100% với LoginForm và MainForm thật, chụp hai ảnh trong `artifacts/t05-a-recheck` và phục hồi chế độ màn hình trước khi thử. T05-A đạt.
- T05-B giữ **BLOCKED**. Cả ba firewall profile hiện đều bật dù báo cáo T05.2 ghi hai profile tắt. Vẫn còn rule 1433 rộng, listener SQL trên mọi giao diện, chưa có kết quả từ PC thứ hai, DPI 125%/150% thực và Windows Service dưới SCM. [Kiểm tra mạng và phương án hoàn tác](README.md#kiểm-tra-mạng-chỉ-đọc-và-phương-án-t05-b)

### T06 · Danh mục ngày 21/12/2026

- Đã tích hợp bảy danh mục qua API và WinForms. Tái sử dụng schema SQL-first và khóa ngoại lịch sử. BR-04 quy định `LastPurchasePrice` do luồng mua ghi, nên danh mục chỉ hiển thị giá nhập gần nhất với `CostRead`. Đổi đơn vị cơ sở yêu cầu nhập lại hệ số. Mã và barcode được đối chiếu cả ở API và database.
- Chạy `dotnet restore SalesManagement.sln --disable-parallel -m:1`, `dotnet build SalesManagement.sln -c Release --no-restore -m:1` và `dotnet test SalesManagement.sln -c Release --no-build --no-restore`. Restore và build đạt, 0 lỗi và 0 cảnh báo. Hồi quy **45 PASS, 0 FAIL, 0 SKIP** gồm 36 ca T01–T05 và 9 ca T06. Publish Windows x64 đạt cho API và Desktop trong `artifacts/publish/t06`.
- API publish xác minh HTTPS loopback, liveness/readiness có kết nối SQL TLS, hai ca từ chối TLS, đăng nhập fixture và đọc danh sách có bearer ở cả bảy endpoint.
- Fixture `SalesManagement_T04_T06_20261221` phục hồi từ bản sao COPY_ONLY của database test T03. Dùng SQL Server thật qua TLS, baseline `SalesManagement.sql` giữ nguyên. Lần chạy ban đầu phát hiện lỗi 500 do deadlock khi cập nhật đồng thời. Catalog xử lý xung đột SQL thành 409 và dùng chung khóa theo transaction với tác vụ quản trị. Chạy lại bộ test chung đạt.
- TST-02/TST-03 đạt phần danh mục và bảo toàn dữ liệu lịch sử fixture. Đã mô phỏng barcode qua phím Enter. Kiểm máy quét thật, luồng ghi sổ và tạo công nợ qua API nghiệp vụ chưa chạy. Ảnh chụp từ WinForms đang chạy với HTTP fixture nằm trong `artifacts/t06-screenshots`. [Ma trận nghiệm thu](TEST_PLAN.md#7-nghiệm-thu-t06)

### T07 · Bắt đầu triển khai

- Checkpoint trước T07 là `c0d023a`. Restore đạt và bộ hồi quy T01–T06 đạt 45 PASS, 0 FAIL, 0 SKIP trên fixture SQL Server riêng qua TLS. Các test catalog dùng fixture T06 do kiểm tra tiền tố tên database, các test xác thực dùng fixture T07 mới. Lần chạy đầu trỏ toàn bộ sang T07 có 2 FAIL do kiểm tra tiền tố của test catalog, sau khi chọn đúng fixture thì đạt.
- Fixture `SalesManagement_T04_T07_20261221` được phục hồi từ bản sao fixture T03 tổng hợp sẵn có. T05-B vẫn BLOCKED. T07 chỉ đánh dấu DONE sau khi triển khai, kiểm thử và đối chiếu đầy đủ.
- Đã triển khai API, parser CSV/XLSX và giao diện nhập/đầu kỳ, lưu preview, post và đối chiếu. Restore/build Release đạt 0 lỗi, 0 cảnh báo. Toàn bộ test đạt **79 PASS, 0 FAIL, 0 SKIP**. Bản publish API và Desktop Windows x64 được tạo tại `artifacts/publish/t07`.
- SQL fixture xác minh bộ số dư mẫu, replay, hai key cạnh tranh, stale preview và rollback giữa lô import. WinForms kiểm tra preview và mô phỏng mất phản hồi, nhưng chưa mô phỏng mất gói sau khi server đã commit. Chưa chạy test chồng đầu kỳ qua luồng mua/bán vì T08/T09 chưa triển khai. [Ma trận và kết quả](TEST_PLAN.md#8-nghiệm-thu-t07)
- TestServer cố ý bỏ phản hồi sau commit thành công. Tra cứu cho thấy lô đã post, retry cùng key giữ một movement, một audit và số dư không đổi. Test dùng fixture SQL thật qua TLS, chưa ngắt LAN thực. Preview nháp không chặn đổi đơn vị cơ sở, ghi sổ sau khi đơn vị thay đổi trả 409. T07-A đạt, T07-B còn phụ thuộc T08/T09; T07 tổng thể giữ IN PROGRESS.

### T08-FINAL · 21/12/2026

- **IN PROGRESS — chưa nghiệm thu SQL/HTTPS.** Giữ commit nền `ae1a4ef0af075358874c4ba3edb6518d84f6498d`; checkpoint nguyên trạng diff và file chưa theo dõi trong `artifacts/checkpoints/t08-final-before/`. Metadata Git chỉ đọc trong phiên này; không tạo commit mới. Bảo toàn toàn bộ mã T08 đã có.
- Rà soát API mua, transaction Serializable + khóa ghi chung với đầu kỳ, số MH/PC, kho/AP/quỹ, snapshot, audit, rowversion và idempotency; không đổi schema/ma trận quyền. Sửa thứ tự thiết lập AutoComplete của ComboBox (lỗi mở editor), thêm tỷ lệ CK tương đương (%) cạnh số tiền. Khi mở lại nháp, CK đã lưu là số tiền cố định; cần nhập lại % nếu muốn giữ tỷ lệ khi đổi lượng/giá.
- TST-05: bổ sung AP đầu 500.000; kiểm trước và sau, ledger, payment liên kết, không có allocation đối trừ (AP chỉ ghi phần chưa trả), audit, idempotency. TST-10: inject lỗi DebtItems/CashMovements/IdempotencyRequests và retry cùng key; kiểm ngày lùi. TST-29: hai HTTP client TestServer có cổng đồng bộ, SQL fixture; kiểm giao dịch thua giữ nháp và không có ledger/payment posted/AP/audit dở dang. T07-B: preview stock/AP riêng trước mua qua API và từ chối post lô cũ; cash đã có đầu kỳ nên preview mới bị từ chối, chưa thể phân lập ca cash preview cũ bị vô hiệu chỉ bởi mua vì quỹ chưa mở không được phép chi.
- Build Release SDK 10.0.405: 0 warning, 0 error. Restore trực tuyến bị chặn (proxy 127.0.0.1:9); restore thành công từ cache package hiện có (`--source C:\Users\MSII\.nuget\packages -p:NuGetAudit=false`), không xác minh được audit NuGet trực tuyến. Dùng `DOTNET_CLI_HOME` trong workspace, `-m:1 -nr:false`. Regression cuối: 70 PASS, 0 FAIL, 27 SKIP (97 kết quả báo cáo; thiếu cấu hình SQL fixture). Lượt đầu 62 PASS/8 FAIL/27 SKIP, 7 lỗi Event Log và 1 lỗi editor; sau sửa editor và chỉ tắt **provider EventLog trong tiến trình test** qua `Logging__EventLog__LogLevel__Default=None`, không đổi cấu hình hệ thống. TRX cuối `artifacts/test-results/t08-full-final.trx`.
- SQLCMD và SqlClient với TLS bắt buộc không mở được kết nối trong phiên hạn chế hiện tại; lần chạy riêng TST-05 trên fixture `SalesManagement_T04_T07_20261221` FAIL tại OpenConnectionAsync, trước khi seed (`artifacts/test-results/t08-sql-connectivity.trx`). Không hạ TLS; không có số dư thực tế để báo PASS TST-05/10/29 hoặc idempotency server. Các ca mới đã compile nhưng chưa thực thi nghiệp vụ SQL.
- Publish framework-dependent Windows x64 API/Desktop thành công vào `artifacts/publish/t08/api/` và `artifacts/publish/t08/desktop/`. Probe HTTPS với chứng chỉ tạm, kiểm trust, loopback và SQL fixture: API thoát tại startup (exit -532462766); chưa health/login/mua thật. Không cài service, không sửa firewall/listener và không restart.
- WinForms STA + HTTP fixture giả lập: mở danh sách/chi tiết có dữ liệu, quyền menu Warehouse/Cashier, xác nhận ghi, mất phản hồi, tra cứu, retry cùng key, khóa sửa/ghi sau post đã chạy. Ảnh `artifacts/t08-screenshots/t08-purchase-list-populated.png`, `t08-purchase-editor.png`, `t08-purchase-posted.png`. Chưa kết nối Desktop tới HTTPS + SQL thật; chưa nghiệm thu toàn bộ barcode, sửa đơn vị, nhập CK, lỗi API, Tab/Enter và DPI thực. Tên dài có thể bị rút gọn trong ô lưới.
- T05-B BLOCKED; T07-A DONE; T07-B BLOCKED (mua chưa nghiệm thu SQL, bán thuộc T09); T08 IN PROGRESS; T09 TODO. Không triển khai in (T14), reversal (T12), bán (T09).

### T08-VERIFY · 21/12/2026

- T08 giữ **IN PROGRESS** (blocker nghiệm thu môi trường), T05-B/T07-B BLOCKED, T07-A DONE, T09 TODO. HEAD `ae1a4ef0af075358874c4ba3edb6518d84f6498d` không đổi; `.git` chỉ đọc theo chính sách phiên, không ghi thử/stage/commit. Checkpoint cũ có đầy đủ 11 file untracked T08; ba tài liệu README/TASKS/TEST_PLAN và các sửa đổi sau checkpoint cần bản mới. Đã sao chép toàn bộ 18 file working tree đang thay đổi, patch và HEAD sang `artifacts/checkpoints/t08-verify-before/`. `git diff --check` sạch, chỉ có thông báo LF/CRLF. Không viết lại mã nghiệp vụ.
- Đã đọc 5 TRX: preflight 80/0/0, full-initial 62/8/27, full-final 70/0/27, UI 1/0/0, SQL connectivity 0/1/0 (PASS/FAIL/SKIP). 27 SKIP do biến môi trường chưa đặt: T03 1, T04 1, T06 2, T07 10, T08 13 (hai Theory có nhiều dòng tham số khi bật fixture). Danh sách đầy đủ kèm lý do từng ca và 70 PASS tại `artifacts/test-results/t08-verify-baseline-inventory.md`. Không coi đây là regression mới.
- Windows account hiện hành `TUAN-VI\MSII`, token medium, Administrators deny-only; quyền ghi artifacts đạt, truy vấn CIM Win32_Service bị Access denied nhưng Get-Service xác nhận MSSQL$MSI Running. DNS TUAN-VI phân giải, TCP 52246 qua hostname và 127.0.0.1 kết nối được. SDK 10.0.405, ASP.NET Core/Desktop Runtime 10.0.16 x64. Không có biến fixture SQL/password nào trong tiến trình. SQLCMD -E -N qua named instance và fixed TCP port đều lỗi trước SELECT; ODBC SQLSTATE 08001, native 21 / -2146893042 (0x8009030E SEC_E_NO_CREDENTIALS). Chưa xác minh login Windows/SQL, encrypt_option, sự tồn tại hiện tại hay schema/seed fixture. Không có căn cứ kết luận lỗi trust/SAN chứng chỉ SQL; TCP và hostname riêng đã đạt.
- Certificate Store CurrentUser/LocalMachine My/Root đọc được; hai localhost private key hiện hữu ký thử được, một chain trust cục bộ đạt. Tạo/export PFX tạm trong RAM đạt nhưng `X509CertificateLoader.LoadPkcs12` mặc định lỗi `CryptographicException` HResult 0x80090010, Access denied. Probe publish PFX tái hiện Kestrel CertificateConfigLoader.LoadCertificate lỗi Access denied; EventLog sau đó ném AggregateException / InvalidOperationException / Win32Exception(5). Tắt provider EventLog chỉ cho tiến trình probe xác nhận lỗi PFX vẫn còn, exit -532462766. Với cert localhost hiện hữu từ CurrentUser/My và AllowInvalid=false, API publish thực sự khởi động, listen HTTPS loopback; curl client lại lỗi Schannel AcquireCredentialsHandle 0x8009030E, không nhận health/live hoặc ready. Không thay trust, cert store, firewall, listener SQL hoặc service.
- Phê duyệt chạy ngoài sandbox không khả dụng theo chính sách hiện tại (sandbox_approval bị từ chối tự động); chưa kiểm chứng ngoài sandbox nên không khẳng định sandbox là nguyên nhân duy nhất. Chủ dự án chạy PowerShell 7.4+ trực tiếp theo README. `scripts/verify-t08-local.ps1` mặc định chỉ đọc metadata, guard instance/database/TCP/TLS/schema/seed; parse 0 lỗi, chạy thử trong phiên dừng ở SQLCMD T03 trước mọi test ghi. `-RunRegression` là lựa chọn rõ ràng, nhập mật khẩu fixture T04 qua prompt, thiết lập đúng biến, chạy PurchasingSqlTests và full regression, từ chối SKIP. Không tạo `t08-verified-final.trx` khi chưa chạy thật.
- TST-05/10/29, mất phản hồi sau SQL commit, concurrency, quyền API với SQL, T07-B mua, HTTPS health/login/mua và Desktop API thật vẫn chưa nghiệm thu. Rà soát TST-10 thấy kiểm rollback số dư, document/payment, ledger, audit, idempotency và retry; chưa có assert riêng trước/sau DocumentCounters, còn cần kiểm khi môi trường khôi phục. Không đổi test để né lỗi môi trường. Tạm dừng sau chẩn đoán; không triển khai T09.

### T04 fixture recovery · 21/12/2026

- Chủ dự án chạy trực tiếp Windows: SQL/TLS precheck PASS; `t08-verified-purchase.trx` xác minh 16/16 PASS; `t08-verified-final.trx` xác minh 99 PASS, 1 FAIL, 0 SKIP. Auth duy nhất lỗi HTTP 401 tại dòng 80/330. Mã test tái dùng mật khẩu của admin đã tồn tại; chủ dự án không biết mật khẩu cũ. SQLCMD đọc trạng thái admin từ sandbox vẫn lỗi Schannel 0x8009030E; chưa biết locked/active/must-change hiện tại. Không sửa Auth hay fixture cũ.
- Tạo `scripts/new-t04-auth-fixture.ps1`: tên fixture mới có timestamp, giữ baseline gốc, từ chối database tồn tại, guard instance/database/TLS và seed; test Auth bootstrap admin mới theo quy trình chuẩn. `scripts/verify-t08-local.ps1` yêu cầu `-AuthDatabase`, nhận mật khẩu mới qua prompt xác nhận, Auth riêng trước purchase/regression, TRX timestamp chống ghi đè. Parse PowerShell 0 lỗi; mock SQLCMD kiểm đúng database và schema guard, chưa chạy DDL/test thật trong sandbox. Hướng dẫn README mục T08-VERIFY D. Không đánh dấu T08 DONE, không triển khai T09.

### T04 fixture recovery — xác minh thành công trên Windows · 21/12/2026

- Chủ dự án chạy `verify-t08-local.ps1 -AuthDatabase $authDb -RunRegression` ngoài sandbox. Log xác nhận instance `Tuan-Vi\MSI`, TCP, `encrypt_option=TRUE`, Windows Authentication NTLM; các fixture T03/T04 mới/T06/T07 đúng tên, baseline và quyền đạt. Fixture Auth mới `SalesManagement_T04_AUTH_20261221203207642` được xác nhận Fresh baseline trước khi test tự bootstrap. Không cần mật khẩu cũ.
- Đã đối chiếu trực tiếp XML của ba TRX timestamp `20261221_203434_420`: Auth **3 PASS**, Purchasing SQL **16 PASS**, regression **100 PASS**, tất cả **0 FAIL, 0 SKIP**. Restore/build Release thành công theo log Windows. Giữ bằng chứng các lượt cũ nguyên trạng.
- TST-05, ba điểm inject TST-10, ngày lùi, TST-29, idempotency/mất phản hồi sau commit, hai key, stale rowversion, quyền và snapshot đạt theo assertion hiện hữu trên SQL Server fixture thật. T07-B mua stock/AP đạt; cash overlap chỉ trong phạm vi khả thi đã mô tả. Cần đối chiếu trực tiếp DocumentCounters trước/sau rollback (chưa có assert riêng), probe publish HTTPS health/login/mua và Desktop thực nối API HTTPS. TestServer HTTP không phải nghiệm thu publish HTTPS wire.
- T04 recovery đạt; T08 **IN PROGRESS** vì các bằng chứng còn thiếu. T05-B/T07-B BLOCKED, T07-A DONE, T09 TODO. HEAD không đổi; chưa commit vì metadata Git chỉ đọc. Không đổi mã xác thực, SQL/TLS, schema hay nghiệp vụ trong lượt ghi nhận này.

### T08-VERIFY · HTTPS publish trên Windows trực tiếp (21/12/2026)

- Chủ dự án chạy probe publish hiện hữu với fixture `SalesManagement_T04_T07_20261221`: 4/4 PASS (HTTPS live, ready, từ chối CA không tin cậy theo mặc định Windows, từ chối hostname ngoài SAN). Bằng chứng log chủ dự án cung cấp: `artifacts/test-results/t08-https-probe-owner-20261221_205130_048.txt`. Probe dùng CA tạm chỉ cho client, không hạ TLS; không có login hoặc request mua hàng trong probe. Lỗi startup PFX/Schannel cũ không tái diễn ở lượt Windows trực tiếp này.
- Bổ sung assertion cho ba ca inject TST-10 trong `PurchasingSqlTests.cs`: so sánh toàn bộ DocumentCounters trước/sau rollback; nháp không có số; retry cùng key dùng đúng số MH/PC kế tiếp và chỉ tăng từng counter một lần. Chỉ sửa test. Kết quả SQL mới cần chạy Windows trực tiếp; TRX 100/100 trước thay đổi vẫn là bằng chứng lịch sử.
- T08 vẫn IN PROGRESS: chờ kết quả assertion mới, đăng nhập/luồng mua publish HTTPS và Desktop thật. T05-B/T07-B BLOCKED; T09 TODO.
- Build Release sau bổ sung test: PASS, 0 warning, 0 error. SQL assertion mới chưa chạy trong sandbox. Lưu ý .NET CLI first-run khi dùng home mới dưới artifacts in thông báo đã cài development certificate; không chạy lệnh trust, không xác minh thay đổi thực tế trong store, không động chạm chứng chỉ SQL. Không sử dụng chứng chỉ này làm bằng chứng nghiệm thu.

### T08-VERIFY · sửa cô lập fixture giữa các nhóm test (21/12/2026)

- Windows trực tiếp, TRX timestamp `20261221_205308_187`: Auth 3/3 PASS, Purchasing SQL 16/16 PASS (bao gồm cả ba assertion counter mới), full regression 99 PASS / 1 FAIL / 0 SKIP. Ca lỗi DebtItems tại dòng 458 khi đối chiếu sau retry: MH (2,2026) = 162 và PC (6,2026) = 84 như kỳ vọng; chỉ SD (8,2026) khác 242 → 243. Ca rollback compare trước retry không lỗi. T07 và T08 mặc định dùng chung database/store; `OpeningService` cấp SD với DocType=8, xUnit mặc định chạy class khác collection song song. Đây phù hợp với counter đầu kỳ thay đổi bởi test khác, không phải bằng chứng mất counter MH/PC hoặc rollback sai. Không quy kết một request đầu kỳ cụ thể khi chưa có trace tương quan.
- Đưa `PurchasingSqlTests`, `OpeningSqlTests`, `OpeningAuthorizationTests` vào cùng xUnit collection `Shared T07/T08 posting SQL fixture` để cô lập snapshot toàn store trong lượt regression; giữ nguyên assertions tất cả counter, giữ nguyên concurrency hai client/request bên trong từng test. Không tắt parallelism toàn bộ assembly, không sửa production code hay fixture/schema/TLS. Không xóa TRX lỗi. Build Release sau sửa 0 warning, 0 error; cần chạy SQL regression trực tiếp Windows lần nữa. T08 IN PROGRESS, T09 TODO.

### T08-VERIFY · fixture Auth tái sử dụng và phân trang audit (21/12/2026)

- Đợt Windows `t04-auth-20261221_210113_673.trx`: 2 PASS, 1 FAIL, 0 SKIP. Login đã qua; thất bại `CheckAdministrationAsync` dòng 155 khi tìm audit của lần PATCH settings hiện tại. Các giai đoạn purchase/full chưa chạy. Fixture đã tích lũy audit từ các lượt trước, trong đó `TestClock.Advance` mô phỏng hết hạn session đưa thời điểm audit về tương lai. API sắp xếp `OccurredAtUtc DESC, Id DESC`, phân trang mặc định 50; assertion cũ chỉ tìm trang đầu nên không còn phù hợp với fixture tái sử dụng. Không kết luận audit bị mất chỉ từ lỗi này.
- Chỉ sửa `AuthAdministrationTests.cs`: duyệt audit qua API theo `Page`, `PageSize`, `TotalCount`, xác minh metadata/count từng trang; tìm đúng một bản ghi theo marker duy nhất, entity, action, kiểm actor và correlation ID khác rỗng. Khôi phục settings snapshot trong finally kể cả assertion lỗi; lượt thất bại cũ có thể đã để lại tên QA tạm, không sửa/xóa dữ liệu lịch sử. Không sửa Auth, clock nghiệp vụ, thứ tự API, TLS, fixture hoặc schema. Build Release 0 warning/0 error; chưa có TRX SQL sau thay đổi. T08 IN PROGRESS, T09 TODO.

### T08-VERIFY · regression sau hoàn thiện fixture (21/12/2026)

- Đã đối chiếu XML TRX timestamp `20261221_210418_394`: Auth 3/3 PASS, Purchasing SQL 16/16 PASS, full regression 100/100 PASS, tất cả 0 FAIL/0 SKIP. Trong regression xác nhận ba ca inject CashMovements/IdempotencyRequests/DebtItems và Auth SQL PASS; toàn bộ counter trước/sau rollback, MH/PC retry và phân trang audit đã chạy trên fixture SQL thật. Giữ bằng chứng các lượt lỗi trước. HTTPS probe 4/4 trước đó vẫn hợp lệ (không sửa mã production).
- Thêm `scripts/start-t08-desktop-local.ps1` chạy API publish HTTPS loopback và WinForms publish trên fixture Auth mới có mật khẩu biết trước. Guard tên/instance/schema/active admin/TCP/TLS trước startup, dùng cert localhost tin cậy đã có, không cài cert/hạ trust, config ký tạm ngoài repo, health bằng trust mặc định trước khi mở Desktop, tự điền URL và dừng API khi đóng Desktop. Parse 0 lỗi; gọi với tên SalesManagement bị từ chối trước khi thực thi. Chưa chạy full script thực trong sandbox. Quyết định tái dùng fixture Auth QA riêng để không yêu cầu mật khẩu T07 cũ; chỉ nhập dữ liệu giả, không chạy regression song song; không thay fixture T07 hay database nghiệp vụ. Còn nghiệm thu UI thực và post qua HTTPS. T08 IN PROGRESS, T05-B/T07-B BLOCKED, T07-A DONE, T09 TODO.

### T08-VERIFY · Desktop/API publish thực tế (21/12/2026)

- Chủ dự án mở script Desktop QA mục G; đăng nhập admin fixture `SalesManagement_T04_AUTH_20261221203207642` trên WinForms publish kết nối HTTPS `https://localhost:57770`. Kiểm danh sách, chọn NCC/kho, tìm barcode qua nút Tìm hàng, thêm dòng và lưu/mở lại nháp #2; server tính 500.000 đ, thanh toán 200.000 đ, AP phát sinh 300.000 đ. Xác nhận ghi sổ thành công `MH-2026-000002`, phiếu chi `PC-2026-000001`; tra cứu Posted và danh sách khớp, Lưu nháp/Ghi sổ disabled và số lượng/đơn giá không còn settable.
- Dữ liệu giả lập riêng QA08-2121 (hàng, NCC, kho, quỹ mới), lô đầu kỳ `SD-2026-000001`; UI đối chiếu trước 10 chai/400.000 đ, AP đầu kỳ 500.000 đ, quỹ 1.000.000 đ; sau mua 20 chai/900.000 đ và quỹ 800.000 đ, sổ khớp số dư. Đối chiếu AP UI chỉ hiển thị khoản đầu kỳ 500.000 đ, hóa đơn ghi phải trả 300.000 đ; tổng AP 800.000 đ và bình quân 45.000 đ đã có assertion SQL TST-05, chưa truy vấn độc lập riêng chứng từ UI.
- Tên tiếng Việt dài hiển thị rút gọn trong lưới. Thao tác accessibility đổi đơn vị Chai/Thùng phát sinh hộp lỗi mặc định DataGridView System.FormatException (value is not valid), sau đóng hộp lỗi UI hiện lại Chai và server lưu đúng 10 chai. Chưa tái hiện bằng dropdown/bàn phím vật lý; chưa kết luận lỗi nghiệp vụ. Thao tác nhập CK 10% không cập nhật giá trị qua công cụ điều khiển; đã trở về CK 0 trước lưu. CK số tiền/% và mở lại nháp có CK, barcode Enter, Tab, 401/403/409/422, timeout sau commit trên UI thật, DPI và 1366×768 còn chưa nghiệm thu. Quan sát màn hình làm việc 1920×1032; ảnh chụp trực tiếp đã quan sát qua công cụ nhưng chưa lưu được PNG riêng trong artifacts, không thay ảnh HTTP fixture.
- Không thay mã sản phẩm/schema/trust, không ghi database nghiệp vụ. T08 vẫn IN PROGRESS; T05-B/T07-B BLOCKED, T07-A DONE, T09 TODO. HEAD không đổi, .git chỉ đọc.

### T08-UI-FINAL · 21/12/2026

- Checkpoint trước sửa: `artifacts/checkpoints/t08-ui-final-before-20261221_213629_071/` (24 file tracked/untracked + patch + HEAD). Không sửa TLS, SQL baseline, fixture cũ hoặc ghi lại MH-2026-000002. HEAD vẫn ae1a4ef0af075358874c4ba3edb6518d84f6498d.
- Rà soát binding: ComboBox dùng ValueMember Id kiểu long, DisplayMember Caption string. Automation lượt trước set caption trực tiếp vào cell thay vì ID là giả thuyết phù hợp với FormatException; chưa tái hiện bằng dropdown vật lý, không kết luận đây là lỗi thao tác bình thường. PurchaseLines khai báo ValueType long, xóa giá trị cũ trước khi bind danh sách từng dòng, giới hạn commit khi đang chỉnh sửa. Bổ sung SL cơ sở và tooltip hệ số/tên dài, thay hàng có xác nhận (giữ kho, đặt lại SL/giá/KM), chặn đơn vị không hợp lệ khi lưu; Posted dùng đúng tên và hệ số snapshot, không tra lại tên hiện hành. Không nuốt DataError.
- PurchaseEditor cảnh báo preview CK vượt tiền hàng hoặc thanh toán vượt tổng; CK 10% khi save server vẫn lưu amount, không đổi schema. Stale 409 hiển thị rõ, chặn ghi tới khi tra cứu. Mất phản hồi khi tạo nháp mới khóa Lập hóa đơn trong phiên, yêu cầu đối chiếu danh sách trước khi đăng nhập lại; đây là guard UI theo phiên, không phải idempotency create draft bền vững. Retry post tiếp tục key xác định theo document ID như cũ.
- Test WinForms STA HTTP fixture: 5/5 PASS, không FAIL/SKIP, `t08-ui-final-20261221_214131_989.trx` (lượt trước `214011_412` cũng 5/5). Test qua editing ComboBox SelectedValue long, Chai ↔ Thùng 10, 2 thùng → 20, nhiều dòng khác ĐVT, thay hàng, inactive, Posted snapshot/readonly; CK 0/10/100%, 101% lỗi, 500.000 → 450.000, trả 200.000, AP 250.000; mode tiền, đổi SL, lưu/tra cứu không tính hai lần; 403/422/409, mất phản hồi và retry key. Không phải thao tác bàn phím vật lý hoặc ngắt mạng thực.
- Thêm AuthSqlFact PurchaseUsesRealJwtPermissionsActorAndRevocation vào AuthAdministrationTests: tạo dữ liệu/tài khoản QA khác, JWT thật admin/Warehouse/Cashier, kiểm CashExpensePost không cấp Warehouse, post 2 thùng hệ số 10, SQL stock 30/900.000 từ hai hóa đơn CK10%, audit actor, không cost DTO, logout token cũ bị 401 khi post. Chờ TRX Windows trực tiếp; endpoint phiếu chi độc lập thuộc T11, chưa kiểm.
- Restore/build Release 0 warning/0 error; publish lại Desktop win-x64 đạt, API không đổi. Script `scripts/save-t08-desktop-evidence.ps1` parse 0 lỗi, cho người vận hành lưu PNG vật lý và JSON số đo; chưa chạy capture. Giữ ảnh HTTP fixture tách riêng. Chờ regression mới và nghiệm thu thực UI/DPI 1366×768 100%, barcode Enter/Tab/Shift+Tab, CK thực, dropdown vật lý, UI 401 và các ảnh bắt buộc. T08 IN PROGRESS, T05-B/T07-B BLOCKED, T07-A DONE, T09 TODO.


### T08-UI-FINAL — hồi quy Windows trực tiếp · 22/12/2026

- Đã kiểm XML 3 TRX timestamp `20261222_115006_337`: Auth 4 PASS, Purchasing SQL 16 PASS, toàn bộ 103 PASS, 0 FAIL, 0 SKIP; tất cả test mới sau sửa UI đã thực thi. Log chủ dự án: regression 8,1s, build 8,8s.
- JWT thật/SQL: `PurchaseUsesRealJwtPermissionsActorAndRevocation` PASS ở cả lượt Auth riêng và toàn bộ. Admin/Warehouse ghi mua, Cashier bị chặn, Warehouse không có CashExpensePost; token thu hồi không post; audit actor đúng, DTO không lộ giá vốn. Hai đơn vị, CK10%, tồn 30 chai / 900.000 đồng đạt assertion. Endpoint phiếu chi độc lập chưa triển khai (T11).
- TST-05/10/29, rollback counter, idempotency/mất phản hồi sau commit, concurrency, stock/AP opening overlap đều PASS. HTTPS probe 4/4 và happy path Desktop ngày 21/12 là bằng chứng trước sửa UI, không thay thế thao tác vật lý trên bản Desktop mới.
- T08 **IN PROGRESS**: còn nghiệm thu UI thực, ảnh PNG/JSON, 1366×768/DPI 100%, barcode/Tab/Enter, dropdown và CK thực, UI 401; 125%/150% nếu khả dụng. Không chạy lại phục hồi TLS/fixture. T05-B BLOCKED, T07-A DONE, T07-B BLOCKED chờ T09, T09 TODO. HEAD không đổi.


### T08-UI-FINAL — kiểm ảnh nháp #15 · 22/12/2026

- Chủ dự án cung cấp ảnh màn hình 1366×768 (12:13 ngày 22/12) của hóa đơn mua #15 ở trạng thái Nháp. Quan sát: 2 Thùng → 20 đơn vị cơ sở, đơn giá 250.000 đ/thùng, tiền hàng 500.000 đ, CK 50.000 đ (10%), sau CK 450.000 đ, thanh toán 200.000 đ, phải trả 250.000 đ; đã chọn quỹ. Dòng tổng gắn nhãn Server; mode CK số tiền, Lưu nháp disabled và Ghi sổ enabled phù hợp với nháp đã lưu, không có chỉnh sửa chưa lưu theo PurchaseEditor.UpdateActions. Không có lỗi hiển thị trong ảnh; tên dài bị rút gọn.
- Ghi nhận PASS quan sát UI về hiển thị quy đổi, CK số tiền/tỷ lệ tương đương, thanh toán/AP và trạng thái nháp; ảnh không chứng minh chuỗi thao tác dropdown, nhập %, barcode Enter, Tab/Shift+Tab, mở lại từ danh sách, DPI thực, post hoặc ledger. Không coi ảnh gửi qua chat là bộ PNG/JSON vật lý theo README H. Đã kiểm lại XML 3 TRX timestamp `20261222_115006_337` (4/4 Auth, 16/16 Purchase, 103/103 full, không FAIL/SKIP); không chạy hồi quy mới vì nghiệm thu Desktop đang diễn ra và tránh ghi cùng fixture. Không sửa mã hoặc ghi dữ liệu.
- T08 vẫn IN PROGRESS; tiếp tục lưu ảnh/JSON, kiểm thao tác và lỗi UI còn mở, thực hiện post/tra cứu với đối tượng QA mới và quỹ đủ, không post lại chứng từ đã ghi hoặc dùng lại mã hàng QA08-2121 cho ca post mới. T09 TODO.


### T08-UI-FINAL — kiểm trực tiếp Desktop bản publish · 22/12/2026 (12:37–12:41)

- Chủ dự án khởi động API/fixture Auth QA bằng PowerShell Windows và đăng nhập. Trong phiên hạn chế, thử chạy `start-t08-desktop-local.ps1 -Database SalesManagement_T04_AUTH_20261221203207642` trước đó vẫn dừng ở SQLCMD (SSL Provider: No credentials are available in the security package), trước khi khởi động API. Không thay TLS, không chạy test ghi đồng thời với Desktop.
- Computer Use quan sát cửa sổ publish thật, T04 QA / T04-FIXTURE-ADMIN, Đã kết nối; danh sách 15 hóa đơn. Mở #15 từ danh sách: Server tổng 450.000, CK 50.000 (10%), thanh toán 200.000, AP 250.000, 2 Thùng/20 cơ sở. Thử sửa CK tiền thành 40.000 không lưu: preview CK8%, tổng 460.000, AP 260.000, Ghi sổ disabled và Lưu nháp enabled. Tra cứu lại, xác nhận bỏ thay đổi thử của agent; Server trả lại CK50.000/tổng450.000/AP250.000, nháp sạch. Không ghi thay đổi vào #15.
- Mở MH-2026-000010 (chứng từ QA đã post trước đó): 2 thùng/20 cơ sở, gross500.000, CK50.000, tổng450.000, paid0, AP450.000. UI khóa NCC/kho/CK/giá/SL/thêm/bỏ dòng, Lưu nháp và Ghi sổ disabled. Không post lại chứng từ này. Mở form mới không lưu, tìm mã `QA08-2121-SP` và tên `Nước giải khát chai kiểm thử` bằng nút Tìm hàng: đều một kết quả chính xác, Thêm dòng enabled. Đóng form, danh sách vẫn 15 hóa đơn.
- PASS quan sát: mở lại nháp/tra cứu phục hồi, CK theo tiền preview, tìm mã/tên tiếng Việt, Posted chỉ đọc. Dropdown Chai/Thùng và CK ba mode mở được nhưng thao tác chọn với công cụ cửa sổ cha không commit; Enter tương tự không kích hoạt tìm, nút Tìm hoạt động. Một số action báo element not available hoặc point over non-target window. Chưa xác định lỗi UI khi người dùng thao tác thật, không đánh PASS dropdown/Enter/Tab hoặc tạo/post QA mới. Không ghi dữ liệu trong lượt này. 1920×1032 vùng cửa sổ chính quan sát, không đo DPI; ảnh trong nhật ký Computer Use, chưa lưu 5 PNG/JSON vật lý. Chưa kiểm UI 401/timeout thực hay đối chiếu ledger mới. T08 giữ IN PROGRESS, T09 TODO.


### T08 — FINAL ACCEPTANCE · 22/12/2026

- Chủ dự án xác nhận PASS bằng thao tác vật lý trên Desktop publish: Thùng → Chai không lỗi, đổi lại Thùng 2 = 20 chai, CK % nhập 10 tổng 450.000, Tab/Shift+Tab/Enter thành công, tooltip đầy đủ tên. Đây là xác nhận owner, không phải automation; barcode Enter riêng chưa được xác nhận. Không sửa binding/CK/bàn phím hoặc production code. Hồi quy mới nhất 103/103 (Auth 4/4, Purchase 16/16) được kế thừa, không chạy song song Desktop.
- Chuẩn bị hai helper nghiệm thu `scripts/verify-t08-qa-transaction.ps1` (SQL chỉ đọc, guard fixture Auth/TCP/TLS/schema, mã mới cùng bốn danh mục, snapshots before/draft/posted/lookup (thêm recovered sau timeout) và assert ledger/audit/counters/idempotency) và `scripts/verify-t08-screen-evidence.ps1` (kiểm đủ 5 PNG/JSON và 1366×768/96dpi/100%, kích thước cửa sổ khớp). Cú pháp PowerShell không lỗi; mock độc lập TEMP 5/5 stage PASS (gồm recovered), sai stock bị từ chối; mock metadata PASS, file thật thiếu 5/5 nên verifier báo NOT RUN và exit khác 0. Mock không phải bằng chứng thật, không ghi vào artifacts nghiệm thu. Không đổi production source/schema/TLS/firewall/role matrix.
- Kiểm cửa sổ Windows: không có Desktop đang chạy. Script SQL chỉ đọc chạy thử trong sandbox FAIL trước SELECT: ODBC 17 SSL Provider No credentials are available in the security package; không tạo bằng chứng thật, không ghi database. Không có thêm giao dịch QA. README I hướng dẫn ca mới với số dư mở 10 chai/400.000, AP500.000, cash1.000.000; post 2 thùng CK10%/paid200.000, kỳ vọng 30 chai/850.000, AP750.000, cash800.000. Xem TEST_PLAN 13. Không post #15 hoặc chứng từ cũ.
- T08 **IN PROGRESS**: thiếu barcode Enter riêng, mới tạo/lưu/mở/post/lookup và snapshot thực theo ca mới, UI 401/timeout/recovery an toàn, 5 PNG/JSON 1366×768 DPI 100%; chỉ đánh DONE khi đủ bằng chứng. T05-B BLOCKED, T07-B BLOCKED đến nghiệm thu T09, T07-A DONE, T09 TODO; không triển khai T09. `.git` chỉ đọc, không stage/commit; lưu checkpoint working tree riêng nếu có thể.

- Checkpoint working tree: `artifacts/checkpoints/t08-final-acceptance-20261222_125842_532/` (28 file, HEAD, diff, status và manifest SHA-256). Không tạo Git commit vì `.git` chỉ đọc.


### Cập nhật yêu cầu môi trường màn hình (22/12/2026)

1366 × 768 là môi trường tham chiếu tương thích; không bắt buộc đổi độ phân giải khi kiểm thử thường xuyên. Cần hỗ trợ thay đổi kích thước cửa sổ, thích ứng vùng làm việc khả dụng và DPI Windows. Kiểm thử tương thích toàn bộ môi trường màn hình được bổ sung trước phát hành; các kết quả và trạng thái lịch sử ở trên không tự động trở thành PASS.

### T08 · Đối chiếu nghiệm thu ngày 22/12/2026

- **IN PROGRESS.** Bằng chứng thực đạt cho giao dịch ID 16, Barcode Enter, thao tác UI, timeout/phục hồi và 5/5 ảnh hiện hành. Nháp #15 là ca trình diễn riêng. Chi tiết và đường dẫn ở [TEST_PLAN.md](TEST_PLAN.md#14-t08--đối-chiếu-nghiệm-thu-ngày-22122026).
- Giữ kết quả 103/103 regression, Auth 4/4, Purchasing 16/16, HTTPS 4/4. Rà soát bằng chứng này không thay đổi mã ứng dụng.
- Tiêu chí cuối **Desktop 401 do thu hồi phiên: NOT RUN**. Cần quan sát đăng nhập lại và kiểm tra phiên Admin đầu theo README mục J. T05-B **BLOCKED** vì LAN, SCM và DPI 125%/150%. T07-B **BLOCKED** tới nghiệm thu tích hợp T09. T09 **TODO**.

### T08 · FINAL CLOSEOUT ngày 23/12/2026

- **IN PROGRESS.** PASS thao tác Desktop sau thu hồi phiên QA ID 20 theo xác nhận và ảnh đã xem trong phiên. HTTP 401 của GET và refresh, chuỗi probe mục J và cờ access token còn hạn chưa có bằng chứng. Còn thiếu ba ảnh gốc của ca. Hết hạn tự nhiên **NOT RUN**.
- Giữ regression 103/103, Auth 4/4, Purchasing 16/16, HTTPS 4/4, bước đối chiếu SQL 5/5 và bộ ảnh 5/5 sau khi kiểm lại artifact và đối chiếu mã với checkpoint hồi quy. Không chạy lại bộ test. [Ma trận nghiệm thu](TEST_PLAN.md#15-t08--final-closeout-ngày-23122026).
- T05-B **BLOCKED** vì LAN, SCM và DPI 125%/150%. T07-B **BLOCKED** đến nghiệm thu tích hợp T09. T09 **TODO**.

### T08 · Bổ sung probe tự động

- **IN PROGRESS.** Đã tìm thấy và kiểm tra 3/3 ảnh gốc ca Desktop ngày 23/12. Probe HTTP thật QA ID 22 đạt theo mục J. Còn thiếu mã HTTP chi tiết và snapshot SQL trước/sau của cùng lượt probe. [Ma trận nghiệm thu](TEST_PLAN.md#16-t08--kiểm-chứng-http-thu-hồi-phiên).
- Lệnh chạy tự động trong README mục J. Giữ kết quả 103/103, Auth 4/4, Purchasing 16/16, HTTPS 4/4, snapshot SQL 5/5 và PNG/JSON nghiệp vụ 5/5. T05-B và T07-B **BLOCKED**, T09 **TODO**.
- PowerShell parse đạt, guard chặn database nghiệp vụ và HTTP, mock 4/4 đạt gồm luồng chuẩn, status ngoài kỳ vọng, mất phản hồi tạo QA và snapshot lệch. Kiểm kết nối SQL chỉ đọc trong sandbox dừng ở Schannel. Chưa chạy verifier với HTTPS/SQL thật.

### T08 · Chẩn đoán ApiFixtureBinding

- Hồ sơ FAIL `20261223_134844_987_15cc180af58e49f782c8d42eb21304fe` giữ nguyên. Lần chạy dừng trước HTTP và SQL, QaId trống.
- Kiểm tra cổng 49883 xác nhận một listener IPv4 loopback, đúng PID, executable publish, command line launcher, file TEMP và thời điểm sửa. Cấu hình SQL và HTTPS do launcher tạo đúng. PowerShell gán `DbConnectionStringBuilder.ConnectionString` thành mục của từ điển, khiến năm giá trị SQL đọc ra sai. Gọi setter .NET tường minh giúp toàn bộ guard PASS trên API đang chạy.
- Thêm mã lỗi đã lọc theo từng guard và chế độ `-DiagnoseBinding` chỉ đọc. Parse đạt, kiểm cổng không có listener cho `ListenerMissing`, mock 4/4 đạt. Username 68 ký tự, API và service giới hạn 100.
- T08 **IN PROGRESS** chờ chạy probe đầy đủ với HTTP và đối chiếu SQL. T05-B và T07-B **BLOCKED**, T09 **TODO**.

### T08 · Nghiệm thu cuối ngày 23/12/2026

- **T08 DONE ngày 23/12/2026.** Kết hợp ca Desktop QA ID 20 có 3/3 ảnh gốc và lượt HTTP/SQL QA ID 23 độc lập theo mục J. Lượt QA ID 23 đạt HTTP 15/15, kiểm tra 8/8 và đối chiếu 13/13 bảng SQL trước/sau. Access token và refresh token còn hạn đều bị thu hồi, phiên Admin tiếp tục hoạt động. Hết hạn tự nhiên **NOT RUN**. [Biên bản nghiệm thu](artifacts/test-results/t08-final-acceptance-20261223.md).
- Đối chiếu lại 17/17 file mã/test với checkpoint hồi quy. Giữ regression 103/103, Auth 4/4, Purchasing SQL 16/16, HTTPS publish 4/4, snapshot mua 5/5 và PNG/JSON nghiệp vụ 5/5. Ba bước HTTP dự phòng **NOT RUN** trong lượt thành công.
- T05-B **BLOCKED** do nghiệm thu LAN hai PC, Windows Service/SCM và DPI 125%/150% còn mở. T07-A **DONE**. T07-B **BLOCKED** đến khi nghiệm thu tích hợp T09. T09 **TODO**, chờ chủ dự án phê duyệt.
- Tiến độ 18 nhiệm vụ chính T01–T18 gồm **6 DONE**, **2 IN PROGRESS** (T05, T07) và **10 TODO** (T09–T18).

### T09 · Backend A/B ngày 23/12/2026

- **IN PROGRESS**. Đã triển khai API nháp/ghi sổ bán, đọc tồn khả dụng và kiểm quyền theo loại chứng từ trên route dùng chung. Dịch vụ mua, schema và ma trận quyền giữ nguyên.
- Checkpoint trước triển khai `artifacts/checkpoints/t09-backend-before-20261223_141002338Z` gồm 30 file. Restore/build Release đạt 0 warning, 0 error. T09 SQL 13/13 và hồi quy SQL 103/103 PASS, 0 FAIL/SKIP. Hồi quy không có cấu hình SQL đạt 72 PASS, 28 SKIP. [Báo cáo backend](artifacts/test-results/t09-backend-acceptance-20261223.md), [TRX T09](artifacts/test-results/t09-sales-sql-20261223_142027_787_644204be813c4167951907e11c6fdf7f.trx) và [TRX hồi quy](artifacts/test-results/t09-regression-sql-20261223_141650_239.trx).
- T07-B **DONE**. Hồi quy mua kiểm tra preview stock/AP phát sinh trước khi mua và bị từ chối sau mua. T09 kiểm tra preview AR/quỹ bị từ chối 409 sau bán qua API JWT. Ca toàn tuyến API mở đầu kỳ 10 chai/400.000 đ, mua nợ thêm 10 chai/500.000 đ rồi bán 4 chai/240.000 đ thu 180.000 đ. Tồn cuối 16 chai/720.000 đ, AP 500.000 đ, AR 60.000 đ, quỹ 180.000 đ và ledger khớp. Quỹ chưa có đầu kỳ không thể chi mua; tác động thu tiền làm preview quỹ cũ mất hiệu lực đã được kiểm qua bán.
- T05-B **BLOCKED**. WinForms UI-06 và nghiệm thu Desktop T09 **NOT RUN**, chờ chủ dự án thẩm định backend. T08 **DONE**.

### T09 · Giai đoạn C UI-06 ngày 23/12/2026

- T09 **IN PROGRESS**. Chủ dự án đã duyệt triển khai UI-06. Màn hình Bán hàng hỗ trợ tìm/lọc/phân trang, lưu và mở lại nháp, đọc tồn, tính dự kiến, ghi sổ có xác nhận, tra cứu và thử lại với cùng mã giao dịch. Posted chỉ đọc.
- Bổ sung API đọc AR của khách được chọn vì contract giai đoạn A/B chưa cung cấp nợ cũ cho UI theo BR-08. Endpoint chỉ đọc và yêu cầu `SalePost`. Các đường ghi, schema và ma trận quyền giữ như giai đoạn A/B.
- T07-B **DONE** theo bằng chứng tích hợp API JWT/SQL của giai đoạn A/B, đã đối chiếu riêng các tiêu chí stock, AP, AR, quỹ và preview stale. T05-B **BLOCKED**. T10 **TODO**.
- Build Release đạt 0 lỗi/cảnh báo, publish API và Desktop win-x64 đạt. WinForms STA HTTP fixture 15/15, hồi quy Release SQL/TLS 131/131, 0 FAIL/SKIP. [Biên bản giai đoạn C](artifacts/test-results/t09-ui06-stage-c-20261223.md).
- TST-06 trên Desktop publish còn chờ thao tác Windows trực tiếp và đối chiếu fixture QA. [Kết quả kiểm thử](TEST_PLAN.md#19-t09--kiểm-thử-ui-06), [quy trình nghiệm thu](scripts/T09-DESKTOP-QA.md).

### T09 · Giai đoạn D Desktop Final Acceptance ngày 24/12/2026

- T09 **IN PROGRESS**. HEAD `ae1a4ef0af075358874c4ba3edb6518d84f6498d`, working tree chứa mã T08/T09. Đối chiếu checkpoint giai đoạn C khớp SHA-256 59/59. Backend SQL 13/13, WinForms STA với HTTP fixture 15/15 và hồi quy Release SQL TCP/TLS 131/131 là bằng chứng kế thừa, đều 0 FAIL/SKIP.
- `dotnet build SalesManagement.sln -c Release --no-restore` đạt 0 cảnh báo, 0 lỗi. Publish Release framework-dependent win-x64 đạt cho API và Desktop. Probe `sqlcmd -E -N` trên `TUAN-VI\MSI` ngoài sandbox xác nhận TCP mã hóa với xác minh chứng chỉ.
- Fixture mới `SalesManagement_T04_T09_20261224124445196`, ca `QA09-FINAL-20261224124445`. Bootstrap Auth 1/1, HTTPS live/ready đạt qua launcher, tiến trình Desktop publish đã mở. [TRX bootstrap](artifacts/test-results/t09-desktop-auth-SalesManagement_T04_T09_20261224124445196.trx) và [thư mục bằng chứng](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/).
- Chủ dự án xác nhận đã đăng nhập Desktop QA. Snapshot `before` **PASS** sau khi ghi sổ lô đầu kỳ #1 ngày 24/12/2026. Tồn và ledger cùng ghi 20 chai/900.000 đ, AR 0, quỹ và ledger quỹ cùng ghi 1.000.000 đ, chưa có hóa đơn của ca. [Snapshot before](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-before.json).
- Chủ dự án đã lưu và mở lại nháp #1. Khoản thu ban đầu lưu 180 đ, đã sửa và xác minh sau khi lưu lại bằng đầu vào `180000`. Snapshot `draft` **PASS** với tổng 240.000 đ, payment nháp 180.000 đ, kho/AR/quỹ/counter giữ nguyên. Sửa lỗi tái hiện trên SQL thật trong script nghiệm thu: chuyển `RowVersion` qua `binary(8)` và bắt buộc kiểm định dạng/version trước-sau. Parser PASS. Giữ nguyên nội dung bản legacy, thu lại `draft` khi chứng từ còn nháp và xác minh mọi metric cũ khớp. [Snapshot draft](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-draft.json), [bản legacy](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-draft-legacy-missing-rowversion.json).
- Chủ dự án ghi sổ từ Desktop publish. Snapshot `posted` **PASS**, hóa đơn `BH-2026-000001`, phiếu thu `PT-2026-000001`. Doanh thu 240.000 đ, thu 180.000 đ, phải thu 60.000 đ, giá vốn 180.000 đ, lãi gộp 60.000 đ, tồn 16 chai/720.000 đ, quỹ 1.180.000 đ. Ledger, audit, idempotency, counter BH/PT và thay đổi rowversion đều đạt. [Snapshot posted](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-posted.json).
- Chủ dự án xác nhận tìm, lọc, mở lại `BH-2026-000001` và trạng thái chỉ đọc. Snapshot `lookup` **PASS**, tất cả metric bằng `posted`. [Snapshot lookup](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-lookup.json).
- Windows Computer Use không kết nối được native pipe sau khi thử lại và khởi tạo lại. Thao tác UI do chủ dự án thực hiện trong phiên Windows.

### T09 · Đối chiếu Final Closeout ngày 24/12/2026

- T09 **IN PROGRESS**, T10 **TODO** và chưa đủ điều kiện bắt đầu. T05-B **BLOCKED**. TST-06 giao dịch chuẩn **PASS** trên Desktop publish HTTPS và SQL TCP/TLS, gồm bốn snapshot và 48/48 metric ở `posted`/`lookup`. Sáu JSON đã đối chiếu độc lập, giữ bản nháp legacy.
- Kế thừa Release SQL **131/131 PASS, 0 FAIL/SKIP**, gồm Sales SQL **13/13 PASS**, và WinForms STA HTTP fixture **15/15 PASS**. HEAD dirty, mã runtime/test khớp checkpoint C. EXE publish khớp launch, checksum tài liệu nguồn trong PDB khớp giữa publish và bản Release dùng cho test.
- Chờ xác nhận timeout GET → Resume → đọc lại thành công và snapshot `recovered`, PNG/metadata resize trên màn hình hiện tại, cùng các thao tác UI-06 publish chưa có bằng chứng theo ma trận. Các ca còn thiếu dùng đúng phạm vi fixture QA, giữ chứng từ TST-06 đã ghi sổ. [Biên bản closeout và lệnh tiếp tục](artifacts/test-results/t09-final-closeout-20261224.md).

### T09-D · Bổ sung nghiệm thu Desktop ngày 24/12/2026

- **PASS timeout GET và `recovered`**. Chủ dự án xác nhận Desktop báo timeout, Resume đúng API QA và mở lại `BH-2026-000001`. Probe HTTPS loopback ghi nhận timeout lúc 21:06:06 và `Healthy` lúc 21:06:45 (UTC+7). Snapshot `recovered` đạt 48/48 metric giống `lookup` và `posted`. [Probe HTTPS](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-qa-readiness-recovery-20261224_140645_090.json), [snapshot recovered](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-recovered.json).
- Hash API/Desktop DLL publish và mã runtime/test đối chiếu checkpoint vẫn khớp. Giữ bằng chứng hồi quy Release SQL 131/131 và STA HTTP fixture 15/15. T09 **IN PROGRESS**, T10 **TODO**, T05-B **BLOCKED**. [Checklist UI-06 và lệnh thu bằng chứng](scripts/T09-DESKTOP-QA.md#bổ-sung-bằng-chứng-t09-d-sau-closeout).
- **PASS resize trên hóa đơn Posted trong màn hình hiện tại**. Ảnh và metadata `list`, `posted`, `recovered`, `resize` đã được kiểm trực quan. Form hóa đơn 1096×683 ở kích thước thường và 1920×1032 khi phóng to, màn 1920×1080, vùng làm việc 1920×1032, DPI 96. Hai ảnh `resize` trước đó giữ nguyên kích thước chỉ dùng làm lịch sử. [PNG resize đạt](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-real-sale-20261224_141737_520-resize.png), [JSON đo thực](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-real-sale-20261224_141737_520-resize.json).
- Fixture phụ `SalesManagement_T04_T09_20261224141914438`, ca `QA09-UI-20261224141914`, bootstrap 1/1 PASS, launch HTTPS PASS và chủ dự án xác nhận đăng nhập. Probe QA chỉ đọc xác minh lô đầu kỳ #1 20 chai/900.000 đ và Thùng ×10. Đã xem ảnh nhiều dòng/quy đổi, KM, CK tiền và draft. SQL bán chịu **PASS**: 13 chai, CK tiền 72.000 đ, tổng và AR 648.000 đ, thu 0, giá vốn 585.000 đ, lãi gộp 63.000 đ, tồn 7 chai/315.000 đ, không phiếu thu. [Launch fixture phụ](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/launch-20261224_141954_042.json), [SQL bán chịu](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-credit-posted-20261224_145256_314.json).
- Chủ dự án xác nhận nhóm B hoạt động bình thường sau checklist nhập liệu, khách lẻ/thu đủ và phím tắt. Bằng chứng trực quan/SQL riêng áp dụng cho quy đổi, nhiều dòng, KM, CK tiền và bán chịu. Hành vi Desktop của hai ca 422 ngày tương lai và 409 phiên bản cũ **PASS** theo xác nhận và hậu kiểm SQL. Probe API HTTPS publish 4/4 gồm health 200 và ba GET ẩn danh 401. Các ca nhiều vai trò, thu hồi phiên Desktop, 403 và mất phản hồi POST còn chờ bằng chứng riêng. [Biên bản và ma trận cập nhật](artifacts/test-results/t09-final-closeout-20261224.md#t09-d--bằng-chứng-bổ-sung-sau-closeout).

### T09-D · Chốt nghiệm thu ngày 26/12/2026

- **T09 DONE**. Desktop publish qua HTTPS và fixture SQL TCP/TLS đạt UI-06. Giữ nguyên 5 snapshot TST-06, 12/12 nhóm đối chiếu JSON và 48/48 metric giữa `posted`, `lookup`, `recovered`. Kế thừa Release SQL 131/131, 0 FAIL/SKIP và WinForms STA 15/15 sau đối chiếu checkpoint.
- Vai trò Admin/Cashier/Warehouse và giá vốn **PASS**. Warehouse Desktop ẩn Bán hàng, API danh sách bán trả 403. Cashier Desktop mở bán, phản hồi API bỏ trường giá vốn. Thu hồi Cashier QA #3 **PASS**, GET 200 → 401, refresh 401, Admin 200. Chủ dự án xác nhận Cashier về Login và phép đọc tiêu đề cửa sổ xác minh Cashier ở Login, Admin còn cửa sổ chính.
- POST mất phản hồi **PASS** trên nháp #3 của fixture phụ. Desktop báo chưa rõ kết quả và Tra cứu `BH-2026-000002` Posted chỉ đọc. Relay QA chỉ phát lại yêu cầu qua API publish sau Tra cứu thành công, HTTP 200, cùng key và payload. SQL trước/sau replay khớp 28/28 metric. Relay test Release build 0 cảnh báo, 0 lỗi. [Biên bản đầy đủ](artifacts/test-results/t09-final-closeout-20261224.md).
- T10 **READY** về phụ thuộc, backlog **TODO**. T05-B **BLOCKED**. DPI 125%/150%, LAN hai PC và SCM tiếp tục ở mốc đã định.

### T10-A · Nghiệm thu backend ngày 26/12/2026

- **PASS** trên fixture `SalesManagement_T04_T10_20261226134307391` qua SQL Server TCP/TLS. `scripts/verify-t10-local.ps1` build Release với 0 cảnh báo và 0 lỗi, T10 **10/10 PASS**, hồi quy **141/141 PASS**, 0 FAIL và 0 SKIP. [Biên bản và bằng chứng](artifacts/test-results/t10-a-acceptance-20261226.md).
- Áp dụng làm tròn từng lần, dồn dư về lần trả hết và hai quyền thu/chi bổ sung theo quyết định chủ dự án. T10 **IN PROGRESS**. UI-08 và T11 **NOT RUN** trong lượt này. T05-B **BLOCKED**.

### T10-A closeout và khởi động T10-B

Đối chiếu lượt Windows `20261226135034927` của chủ dự án. TRX đủ 10/10 T10 và 141/141 hồi quy, fixture guard kiểm lại qua phiên SQL TCP/TLS. T10-A **DONE**, T10-B chuyển **READY** rồi **IN PROGRESS** khi triển khai UI-08. [Biên bản closeout](artifacts/test-results/t10-a-closeout-20261226.md).

T10-B đã triển khai WinForms UI-08, preview server, bộ lọc và phục hồi theo ID. Kiểm kỹ thuật đạt 22/22 STA, 11/11 SQL và 164/164 hồi quy. Bản publish Windows x64 và bộ hướng dẫn/đối chiếu QA đã có. T10-B **IN PROGRESS** chờ nghiệm thu Desktop vật lý. [Kết quả kỹ thuật](TEST_PLAN.md#t10-b--kết-quả-kỹ-thuật-ui-08), [hướng dẫn Windows](scripts/T10-DESKTOP-QA.md).

Runner `verify-t10-desktop-e2e.ps1` đã tách API seed, UI Automation và SQL đối chiếu. Kết quả theo lượt nằm trong `artifacts/t10-desktop-e2e`. T10-B chỉ đóng sau khi kiểm tra đầy đủ bằng chứng bắt buộc. [Lệnh Plan/Run](scripts/T10-DESKTOP-QA.md#chạy-bộ-tự-động).

Lượt Windows `20261227124105894` dừng ở SaleDebt sau snapshot `before`. Hóa đơn gốc `BH-2026-000001` đã ghi sổ, 12 HTTP request seed và tra cứu đều đạt, bước chờ `ReturnSave` hết thời gian. Chạy lại bằng `.\scripts\verify-t10-desktop-e2e.ps1 -Run -Scenario SaleDebt` trên fixture mới mặc định. Chỉ chạy cả bốn ca chuẩn sau khi SaleDebt đạt đủ `before`, `draft`, `posted`, `lookup`. [Evidence của lượt dừng](artifacts/t10-desktop-e2e/20261227124105894/summary.md).

SQL chỉ đọc qua TCP/TLS trên fixture của lượt dừng xác nhận hóa đơn `BH-2026-000001` vẫn Posted, tổng 240.000 đ và chưa thu. Có 0 phiếu trả liên quan và 0 yêu cầu `return.post` trong store QA. Sổ kho có 2 dòng, tồn ròng 16 chai trị giá 720.000 đ. Sổ nợ có 1 dòng 240.000 đ, sổ quỹ có 1 dòng 1.000.000 đ. Counter năm 2026 chỉ có loại 1 và 8, cả hai ở `NextNumber = 2`. Fixture và evidence của lượt này được giữ lại.

Runner lấy `TabItem` để chọn tab và tìm `Pane` cùng ID để giới hạn danh sách. Editor do MainForm sở hữu được xác minh qua PID, handle và quan hệ owner. Các nút mở modal dùng `BM_CLICK` bất đồng bộ trên handle đã xác minh. Hộp xác nhận native có thể biểu diễn ID 6 thành `Pane` với class `Button`. Script SQL snapshot chuyển `rowversion` qua `binary(8)` để SQLCMD xuất đủ chuỗi hex và so sánh chính xác giữa các stage. SaleDebt riêng đạt đủ `before`, `draft`, `posted`, `lookup` trên bản publish Windows của fixture `SalesManagement_T04_T10_20261227125934344`. [Summary và evidence](artifacts/t10-desktop-e2e/20261227125934344/summary.md).

Lượt chạy chung đầu đạt hai ca bán, sau đó phát hiện race khi xác minh focus ô lượng trả của `PurchaseDebt`. Runner dùng `ValuePattern` trên đúng ô khi có hỗ trợ, kiểm giá trị đọc lại và vẫn xác minh preview. Đường nhập bằng phím chờ đúng cửa sổ foreground và đúng ô. SaleDebt chạy riêng lại trên fixture `SalesManagement_T04_T10_20261227130503523` đạt đủ bốn stage. Sau đó `SalesManagement_T04_T10_20261227130555374` đạt **4 PASS, 0 FAIL, 11 NOT RUN**, với 16 snapshot SQL và 12 ảnh cửa sổ. Build Release và publish đạt, dọn đủ PID QA, SHA256 bản publish trùng lượt ban đầu. T10-A **DONE**, T10-B **IN PROGRESS**, T11 **TODO**. [SaleDebt riêng](artifacts/t10-desktop-e2e/20261227130503523/summary.md), [bốn ca chuẩn](artifacts/t10-desktop-e2e/20261227130555374/summary.md).

### T10-B · Checkpoint lịch sử trước closeout

Đối chiếu lại evidence bốn ca chuẩn và SHA256 bản publish. Lượt smoke helper Advanced trên fixture `SalesManagement_T04_T10_20261227133103456` đã tìm đúng hóa đơn, lưu và mở lại nháp #2, xác nhận đúng 120.000 đ rồi chọn Không. Hai snapshot SQL trước/sau hủy khớp. Khi tiếp tục ngày 28/12/2026, kiểm lại nháp #2 vẫn ở trạng thái Draft, không có bút toán kho trả hàng hay idempotency `return.post`. PID API, Desktop và PowerShell QA của lượt trước đã thoát. [Snapshot trước](artifacts/t10-desktop-qa/SalesManagement_T04_T10_20261227133103456/sql-smoke-before-cancel.json), [snapshot sau](artifacts/t10-desktop-qa/SalesManagement_T04_T10_20261227133103456/sql-smoke-after-cancel.json).

- `HistoricalUnitsAndMultiReturn` và `ExcessQuantity` **PASS**. Sau hai lần trả 0,2 và 0,3 thùng ×10, UI và API cùng thấy còn 8 rồi 5 chai. SQL khớp giá trị trả 120.000 đ và 180.000 đ, vốn 90.000 đ và 135.000 đ. Ca trả 6 khi còn 5 nhận cảnh báo Desktop và HTTP 409 với snapshot SQL nguyên trạng. [Evidence](artifacts/t10-desktop-e2e/20261228041835629/summary.md).
- `InsufficientStock` và `InsufficientCash` **PASS**. SQL trước/sau lần bị chặn khớp. Sau khi bổ sung tồn hoặc quỹ bằng chứng từ nghiệp vụ, Desktop xác nhận lại và ghi sổ đúng nháp ban đầu. Snapshot tra cứu khớp snapshot đã ghi sổ. [Evidence](artifacts/t10-desktop-e2e/20261228041704346/summary.md).
- Ảnh Advanced ghi bằng HWND thuộc đúng Desktop QA và thu kích thước cửa sổ, vùng làm việc cùng DPI từ Windows. Luồng ảnh Standard dùng cơ chế đã nghiệm thu.
- `StaleVersion` và `PreviewChange` **PASS**. Hai phiên Desktop mở cùng nháp #2, phiên B lưu trước, phiên A bị chặn rồi tra cứu được phiên bản B. Với nháp #4, khoản giảm nợ còn 0 đ và hoàn tiền tăng lên 120.000 đ. Desktop yêu cầu xác nhận mới. Sau khi chọn Không, snapshot SQL khớp thời điểm trước thao tác ghi sổ. [Evidence](artifacts/t10-desktop-e2e/20261228042806990/summary.md).
- Security **4 PASS**. Cashier và Warehouse ghi sổ đúng loại và audit đúng actor. Hai vai trò lưu được nháp có hoàn, API chặn ghi sổ, Admin hoàn tất đúng ID. Desktop và HTTP ẩn trường vốn với vai trò hạn chế. Thu hồi đưa Desktop Warehouse về LoginForm, access và refresh đều trả 401 trong khi Admin vẫn đọc được. Đối chiếu SQL sau lượt chạy có sáu phiếu Posted và sáu khóa `return.post`. PID QA đã thoát, SHA256 bản publish khớp lượt Standard. [Evidence](artifacts/t10-desktop-e2e/20261228043430272/summary.md).
- Recovery **4 PASS**. GET timeout và POST mất phản hồi chạy trên hai fixture mới. GET hủy sau khoảng 8 giây rồi tra cứu đúng ID. Với POST, SQL xác nhận đúng một lần ghi sổ trước khi relay replay. Sau GET Posted, replay đúng key và payload trả cùng kết quả, snapshot SQL giữ nguyên. Resize, phím tắt, mặc định Không, hủy và tooltip được kiểm ở DPI 96. [GET](artifacts/t10-desktop-e2e/20261228044901686/summary.md), [POST](artifacts/t10-desktop-e2e/20261228044952565/summary.md), [bàn phím](artifacts/t10-desktop-e2e/20261228044619421/summary.md), [tooltip](artifacts/t10-desktop-e2e/20261228044813549/summary.md).
- Kiểm tra chéo **18 PASS** qua các lượt riêng, 90 snapshot SQL và 65 PNG có metadata. Bốn SHA256 API/Desktop khớp lượt Standard, giữ kết quả regression 164/164. Kiểm parser 17 script, Plan, alias, guard fixture, build relay Release và cleanup tiến trình đều đạt. T10-B **IN PROGRESS** chờ chủ dự án duyệt bằng chứng, T11 **TODO**.

### T10 · Closeout ngày 28/12/2026

Chủ dự án chấp thuận đóng nghiệm thu sau khi đối chiếu bằng chứng. Đã kiểm 18/18 ca Desktop publish, 90 snapshot SQL, 65 PNG giải mã khớp metadata, bốn SHA256 và TRX regression 164/164. SQL QA kiểm lại qua TCP/TLS, hai ca Recovery khớp các snapshot sau phục hồi. Không còn tiêu chí T10 bắt buộc thiếu bằng chứng hoặc lỗi P0/P1 còn mở trong phạm vi này. **T10-A DONE, T10-B DONE, T10 DONE**. T11 đủ điều kiện bắt đầu, backlog **TODO**. T05-B **BLOCKED** với DPI 125%/150%, LAN hai PC, Windows Service/SCM và nghiệm thu hạ tầng. [Biên bản closeout](artifacts/test-results/t10-final-closeout-20261228.md)

### T11-A · Nghiệm thu ngày 28/12/2026

**DONE**. API hỗ trợ bốn loại phiếu, tạo/sửa/tra cứu nháp, ghi sổ, tra cứu nợ còn dư, FIFO và đọc sổ AR/AP/quỹ. Ghi sổ dùng transaction và khóa hiện hành, kiểm lại số dư và phân bổ trước khi cấp số. Giữ schema và ma trận quyền hiện hành. Cashier chỉ được thu AR từ hóa đơn bán đủ điều kiện. [API](ARCHITECTURE.md#t11-a--thu-chi-và-công-nợ)

Chạy `.\scripts\verify-t11-local.ps1`. Release có 0 cảnh báo, 0 lỗi. SQL TCP/TLS đạt 7/7, hồi quy đạt 171/171, 0 fail và 0 skip. T11-B, T11-C và T12 vẫn **TODO**. T05-B vẫn **BLOCKED**. [Nghiệm thu backend](TEST_PLAN.md#t11-a--nghiệm-thu-backend-ngày-28122026), [checkpoint](PROGRESS.md)

### T11-B · Bàn giao ngày 28/12/2026

**DONE** cho UI-09/10/11. Release 0 cảnh báo, 0 lỗi. STA 26/26, SQL 13/13 và hồi quy 203/203, 0 fail và 0 skip. Đã publish API/Desktop Windows x64 và kiểm bốn SHA256. T11 tiếp tục **IN PROGRESS** cho đến khi nghiệm thu T11-C. [Kết quả kỹ thuật](TEST_PLAN.md#t11-b--kiểm-thử-desktop-ngày-28122026), [ma trận T11-C](scripts/T11-DESKTOP-QA.md)
