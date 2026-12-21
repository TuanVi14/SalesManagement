# Danh sách nhiệm vụ triển khai dành cho Codex

SM-TASKS | v0.1.0 | Cập nhật thực hiện ngày 20/12/2026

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
| T07 | G2 | Import preview/commit CSV/Excel và opening stock/AR/AP/cash, đối chiếu, template file | T03/T06 | T07-A và T07-B đều đạt | IN PROGRESS |
| T07-A | G2 | Nền tảng import và ghi sổ đầu kỳ, ledger, idempotency và quyền | T03/T06 | FR-04/20, BR-03, TST-04/31 phần độc lập | DONE |
| T07-B | G2 | Nghiệm thu đầu kỳ chồng nghiệp vụ mua/bán qua luồng API | T07-A/T08/T09 | TST-04 tích hợp nghiệp vụ | BLOCKED |
| T08 | G2 | Lệnh post mua và thanh toán; draft/posted; cost bình quân, stock/cash/AP atomic, UI mua | T06/T07-A | FR-06/09/10 phần mua, BR-01/02/04/10/13, TST-05/10/29 | IN PROGRESS |
| T09 | G2 | Lệnh post bán; discount, multi-unit, stock/cost/AR/cash atomic, customer retail, idempotency, UI bán/check kho | T08 | FR-05/09, BR-01/05/13, TST-06–10/27/28; test concurrent thật | TODO |
| T10 | G3 | Trả bán/trả mua theo gốc, lượng còn trả, cost chính xác, đối trừ/refund, màn hình UI-08 | T08/T09 | FR-07/08, BR-06/07, TST-11/12/29 | TODO |
| T11 | G3 | Phiếu thu/chi, phân bổ khoản nợ, sổ công nợ/cash, UI-09/10/11 | T08/T09 | FR-10/11/12, BR-08/10, TST-13/29; atomic allocations | TODO |
| T12 | G3 | Kiểm kê, điều chỉnh, approval, stale check; hủy chứng từ/phiếu và reversal, audit | T09/T10/T11 | FR-09/13/19, BR-09/11, TST-14/17/28 | TODO |
| T13 | G3 | Report stock summary/ledger, sales/purchases, net revenue/cost/gross profit, dashboard, bộ lọc và drill-down | T10/T11/T12 | FR-14/15/16/21, UI-02/10–13; TST-18/21/30 | TODO |
| T14 | G3 | Print preview và print snapshot A4 chứng từ/báo cáo, hiển thị bảng kê, xử lý lỗi máy in/print again | T08/T09/T11/T13 | FR-09/16/17, TST-19/30; test máy in Windows pending nếu thiếu | TODO |
| T15 | G4 | Backup/verify tự động/ngày và thủ công, retention, admin UI, reconciliation report, runbook restore DB thử | T03/T11/T12/T13 | FR-18/19, NFR-04/08, TST-20/26; đo RPO/RTO | TODO |
| T16 | G4 | Security review, concurrency tests, load/performance, UI keyboard/DPI/Vietnamese, regression; fix P0/P1 | T04/T09–T15 | TST-01–31; NFR-01..08; kết quả PASS/FAIL/NOT RUN minh bạch | TODO |
| T17 | G4 | Đóng gói server/client, config HTTPS/firewall, migration/update/rollback checklist, README hướng dẫn | T05-A/T05-B/T15/T16 | TST-22/25 trên 2 PC; rebuild sạch; nghiệm thu deployment | TODO |
| T18 | G5 | Pilot cửa hàng ít nhất 2 tuần, dữ liệu đã được cho phép, đối chiếu hàng ngày, ghi lỗi và quyết định | T17/T05-B | ROADMAP G5; 0 sai lệch, 0 P0/P1, chủ dự án nghiệm thu | TODO |

T06 được triển khai sau T05-A theo thứ tự phát triển có điều kiện. T05-B vẫn là điều kiện bắt buộc trước nghiệm thu triển khai thực tế, T17 và T18. T05 chỉ chuyển sang DONE khi cả hai nhóm đạt.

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
