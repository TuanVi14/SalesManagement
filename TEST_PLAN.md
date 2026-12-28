# Kế hoạch kiểm thử và nghiệm thu

SM-QA | v0.1.0 | Cập nhật T11-B ngày 28/12/2026

## 1. Chiến lược và môi trường

- Unit xUnit kiểm thử BR-01..14: tiền, đơn vị, chiết khấu phân bổ, trạng thái, giá vốn, quyền nghiệp vụ. Dữ liệu giả lập deterministic.
- Integration API + SQL Server Express hoặc SQL Server compatible test DB riêng, migrations thật, dùng fixture/reset database test. In-memory có thể dùng cho unit nhưng không chứng minh concurrency/SQL constraints. Chạy parallel nhiều HTTP clients, barrier để request cùng lúc, assert DB sau test.
- E2E Windows: ít nhất hai PC thật hoặc môi trường Windows tách biệt nối LAN, server Windows, URL/cert thật, máy in mục tiêu, vai trò đầy đủ. Ngắt Internet riêng biệt với LAN. Không đưa dữ liệu cá nhân thật vào test.
- Performance: dữ liệu giả lập 10.000 sản phẩm, 100.000 dòng chứng từ, 5 người dùng đồng thời (giả định ban đầu), ghi rõ máy chủ OS/CPU/RAM/disk/LAN, thời lượng, warmup, p95, mẫu lỗi. Nếu cửa hàng thực tế khác, cập nhật NFR và test.
- Backup/restore: backup test DB, restore sang tên DB khác, verify integrity và số lượng/hash/tổng sổ; không overwrite production. Ghi RPO/RTO thực đo; thử restart dịch vụ và client.
- Security: kiểm tra 401/403, quyền cấp đối tượng/field, request payload giả, TLS validation, secrets scan, log và backup quyền. Không thử phá hệ thống bên ngoài dự án.

Chuẩn bị seed: store mẫu, kho K1/K2, hàng SP01 base chai/thùng 12 chai, SP02 có số lẻ, người dùng 3 roles; khách A, nhà cung cấp B; mở đầu kỳ 10 chai giá trị 400.000, quỹ tiền mặt 1.000.000, AR/AP giả lập phù hợp từng test. Ca chạy độc lập hoặc reset; ghi số/giá/ledger dự kiến. Dữ liệu từ ảnh tham chiếu không được dùng làm seed.

## 2. Ma trận kiểm thử chức năng

| ID | Trace | Bước kiểm tra | Kết quả mong đợi |
|---|---|---|---|
| TST-01 | FR-01 | Đăng nhập đúng/sai, đổi mật khẩu, vô hiệu user, refresh/revoke phiên | 200 cho đúng, 401 khi sai/hết hiệu lực; 403 thiếu quyền; không lộ bí mật |
| TST-02 | FR-02, BR-01 | Tạo SP mã trùng, barcode trùng, factor 0, quét mã, sửa đơn vị đã phát sinh | Lỗi đúng trường, không trùng; hệ số snapshot lịch sử giữ nguyên; 2 thùng 12 +3=27 |
| TST-03 | FR-03 | Tạo đối tác cả AR/AP, filter mã/tên/điện thoại, vô hiệu đã có lịch sử | Hiển thị đúng; không xóa lịch sử; hai chiều độc lập |
| TST-04 | FR-04 / FR-20, BR-03 | Import preview dòng hợp lệ/sai/trùng, commit lại cùng key | Preview không ghi; lỗi rõ dòng; chỉ ghi lô hợp lệ một lần; ledger=balance; cấm mở đầu kỳ chồng nghiệp vụ |
| TST-05 | FR-06, BR-04 | Tồn 10/400k, nhập 10 giá 50k, trả 200k | Tồn 20/900k, bình quân 45k, AP 300k, cash out 200k |
| TST-06 | FR-05, BR-01/05 | Bán 4 giá 60k từ tồn TST-05, trả 180k | Net 240k; cost 180k; tồn 16/720k; AR 60k; gross 60k |
| TST-07 | FR-05, BR-01 | Dòng gross 100k+200k CK 10%; thêm test số lẻ, midpoint, KM 0, dư 1 đồng | Net 90k+180k; tổng đúng; phân bổ nguyên đồng; KM vẫn giảm tồn/giá vốn |
| TST-08 | FR-05, BR-13 | Tồn 10, đồng thời A bán 7 B bán 5 bằng barrier | Một thành công, một 409; tồn 3/5 đúng theo thứ tự; không âm; ledger khớp, AR/cash đúng một giao dịch |
| TST-09 | FR-05 / FR-09 / FR-10, BR-13 | Post cùng key đồng thời và retry sau khi mất phản hồi; thử cùng key khác payload | Một document, số, movement; retry trả cùng kết quả; mismatch 409 |
| TST-10 | FR-05 / FR-06 / FR-09 | Inject lỗi sau ghi dòng/trước ledger hoặc commit; chạy validation ngày lùi, số dư thiếu | Rollback toàn bộ; không số trùng/partial; lỗi ngày/tồn/quỹ hợp lệ |
| TST-11 | FR-07, BR-06 | Trả một phần bán 120k, AR 60k, cost gốc 90k | AR giảm 60k; hoàn tiền 60k; nhập lại cost 90k; giảm net/cost kỳ trả; trả quá bị lỗi |
| TST-12 | FR-08, BR-07 | Trả 2 đơn vị mua gốc 50k, hiện cost 45k, đủ tồn | AP giảm/thu 100k; tồn giá trị giảm 90k; chênh lệch +10k riêng; chặn quá lượng gốc, thiếu tồn |
| TST-13 | FR-10 / FR-11 / FR-12 | AR 100k, A thu 70k và B thu 70k đồng thời; thu/chi khác | Một phiếu thành công, dư 30k; không âm và tiền tăng 70k; phiếu khác không đổi doanh thu |
| TST-14 | FR-13 / FR-14 | Kiểm kê 8 so với 10, stale version do bán xen vào, duyệt và thử điều chỉnh dương Q=0 | Stale 409; khi hợp lệ delta=-2 theo cost; tăng Q=0 cần giá có căn cứ; audit, không tạo nợ |
| TST-15 | FR-01 / FR-19, NFR-03 | Cashier gọi API giá vốn/admin, Warehouse void, sửa userId payload; token bị thu hồi | 403/401; dữ liệu nhạy cảm không trả cho vai trò sai; audit ID thật |
| TST-16 | NFR-03 / FR-08 | Cert không tin cậy, connection secret/token scan repo/log, SQL port từ client, input độc hại | Kết nối fail an toàn; không secret; DB không truy cập trực tiếp; input parameterized/validated |
| TST-17 | FR-09 / FR-11 / FR-12, BR-11 | Hủy nháp; hủy post có/không downstream, đảo lần hai, hủy phiếu nợ | Nháp không ledger; đúng điều kiện thêm reversal; downstream/reversal trùng bị chặn; số gốc giữ |
| TST-18 | FR-14 / FR-15 / FR-16, BR-12 | Giao dịch trước kỳ/trong kỳ/cuối ngày, return/reversal kỳ sau, lọc nhiều hàng/đối tác | Đầu + tăng - giảm = cuối; không đảo lịch sử; net/gross/cost khớp; tổng filter đúng |
| TST-19 | FR-17 / FR-09 / FR-16 | Chỉnh thông tin cửa hàng/máy in, in nháp/post, sửa tên hàng sau post, thử lỗi máy in rồi in lại | Nháp watermark; print snapshot; không phát sinh giao dịch mới; tiếng Việt, không cắt trang |
| TST-20 | FR-18 / FR-19, NFR-04 | Backup rồi restore DB thử; giả lập backup lỗi; đối chiếu ledger/projection cố tình lệch trong test | Backup verify và restore thành công; RPO/RTO đo được; cảnh báo và báo sai lệch, không tự sửa |
| TST-21 | FR-21 | Tổng quan có phân quyền và dữ liệu mẫu, chọn kỳ, data rỗng | KPI theo kỳ đúng, quyền không lộ, 0/rỗng rõ, drilldown đúng |
| TST-22 | NFR-06 | 2 PC LAN, ngắt Internet, ngắt LAN lúc nhập/lúc post, restart API | Internet mất vẫn hoạt động; LAN mất không ghi offline; giữ key/tra cứu; Windows Service khởi động lại |
| TST-23 | NFR-02 | Tải README 5 users, 10k SP/100k lines; đo p95 và lỗi | p95 tìm <=1 giây, post 5 dòng <=2 giây, báo cáo tháng <=5 giây; không partial/duplicate |
| TST-24 | NFR-05 | Người được hướng dẫn tạo hóa đơn 5 mặt hàng bằng bàn phím/scan; DPI, tên dài, màn hình 1366×768 | <=60s mục tiêu; không mất nút/ô quan trọng, tiếng Việt đầy đủ |
| TST-25 | NFR-07 | Cài server/client mới, nâng cấp trên copy DB, build/test sau migration, kiểm tra client version | Hướng dẫn tái lập, migration không mất dữ liệu, phiên bản tương thích, rollback plan |
| TST-26 | FR-18 / FR-19, NFR-08 | Truy cập backup/audit sai quyền, xem log lỗi, import dữ liệu giả | Chỉ admin phù hợp, log có traceId không password/token, không dữ liệu khách thật |
| TST-27 | FR-05 / FR-06, BR-05/01 | Nhiều dòng cùng hàng 2 đơn vị, bán hết, chiết khấu toàn bộ, precision quá giới hạn | Gộp qty khi kiểm tồn; V=0 nếu Q=0; CK đúng; không float/overflow |
| TST-28 | FR-09, NFR-01 | 2 người sửa cùng draft/version, một post trong lúc người kia sửa | Stale update 409; posted bất biến; không mất thay đổi hoặc post hai lần |
| TST-29 | BR-10/11, NFR-01 | Đồng thời chi 700k từ quỹ 1 triệu hai request; hoàn tiền thiếu quỹ | Một thành công, một bị chặn; balance 300k; nháp refund giữ, không ghi partial |
| TST-30 | FR-15 / FR-16 | Lọc dòng hóa đơn một phần, kiểm tra tổng, export/print unicode dài | Tổng lọc ghi đúng loại; không nhầm tổng hóa đơn; nội dung không bị cắt |
| TST-31 | FR-20 | CSV UTF-8, Excel ô dữ liệu, dữ liệu sai format/mã lạ; batch commit lỗi giữa chừng | Không thực thi macro; lỗi theo dòng; rollback; không commit trùng |

## 3. Tiêu chí và phân loại lỗi

- P0 (chặn nghiệm thu): mất dữ liệu, lộ dữ liệu, vượt quyền, sai tiền/nợ/kho, post trùng hoặc không restore được.
- P1 (nghiêm trọng): luồng nghiệp vụ cốt lõi thất bại, crash, không dùng LAN, không thể in theo nhu cầu đã xác nhận.
- P2/P3: lỗi phụ, giao diện hoặc tối ưu có workaround; ghi backlog, đánh giá tác động.

G4: tất cả ca tự động bắt buộc pass trên SQL Server thật và ca Windows/LAN đã chạy; P0/P1=0 chưa xử lý. G5: ít nhất 2 tuần pilot, đối chiếu doanh thu/kho/nợ/quỹ theo ngày không lệch, tạo hóa đơn mục tiêu <=60s, RPO/RTO đạt hoặc phương án điều chỉnh chủ dự án xác nhận. Test không chạy phải ghi NOT RUN; không tính pass. Không quy đổi tỷ lệ pass thành xác suất thành công.

## 4. Mẫu ghi kết quả

| TestID | Commit/build | Môi trường | Dữ liệu seed | Dự kiến | Thực tế | PASS/FAIL/NOT RUN | Log/ảnh an toàn | Bug/Người xử lý |
|---|---|---|---|---|---|---|---|---|
| TST-01 | Chưa có | Chưa có | Mẫu | Theo bảng | Chưa chạy | NOT RUN | — | — |

Tạo nhật ký chi tiết khi Codex chạy. Với test lỗi, lưu bước tái hiện tối thiểu và trạng thái DB; sửa rồi rerun test liên quan và regression. Hạn chế dữ liệu nhạy cảm trong log/chụp màn hình. Lệnh build/test thực tế được cập nhật README/TASKS.

## 5. Kết quả T04 ngày 20/12/2026

| Phạm vi | Môi trường | Kết quả |
|---|---|---|
| FR-01 và TST-01 | API và SQL Server 2022 test riêng | PASS đăng nhập, khóa, đổi mật khẩu, đặt lại mật khẩu, phiên hết hạn, rotation đồng thời, thu hồi, vô hiệu tài khoản và bootstrap CLI |
| FR-17 phần T04 | API SQL Server test và WinForms qua HTTPS loopback | PASS đọc/cập nhật tên, địa chỉ, điện thoại theo quyền; cấu hình URL và kiểm tra kết nối từ WinForms |
| TST-15 phần T04 | API trên SQL Server test | PASS 401/403, quyền Cashier/Warehouse ở các endpoint quản trị, audit dùng danh tính từ bearer và DTO không chứa hash. Gọi nghiệp vụ giá vốn và hủy chứng từ thuộc các nhiệm vụ triển khai API tương ứng |
| TST-16 phần T04 | Windows UI Automation, Kestrel HTTPS loopback, rà soát mã và log | PASS chặn HTTP, từ chối chứng chỉ sai hostname trong WinForms và xác nhận client từ chối chuỗi chứng chỉ chưa tin cậy. Kết nối qua chứng chỉ tin cậy đạt. Log không chứa mật khẩu hoặc token fixture. Desktop gọi API, không có tham chiếu SQL Server. Chưa kiểm cổng SQL từ một PC LAN khác |

Chi tiết build, phạm vi kiểm tra và dữ liệu test nằm trong [TASKS.md](TASKS.md).

## 6. Nghiệm thu T05

Các ca WinForms dùng cửa sổ thật với phản hồi API giả lập. Bộ kiểm thử API chạy độc lập với SQL Server test riêng. Gói publish được chạy như tiến trình loopback ở môi trường `Deployment`, dùng TLS và trust riêng của phép thử. SCM, cấu hình mạng và thiết bị thật cần kiểm riêng.

| Tiêu chí | Trạng thái | Bằng chứng hoặc bước còn lại |
|---|---|---|
| UI-01 · Kiểm tra URL, đăng nhập sai/đúng, mở MainForm và quay về LoginForm | PASS | WinForms STA, `DesktopConnectionTests`, hồi quy T04 trên SQL. |
| UI-02 · Điều hướng và 6 KPI trạng thái chờ | PASS | WinForms STA, Dashboard Admin, ảnh các vai trò. Dữ liệu báo cáo thuộc T13. |
| Quản lý phiên, đổi mật khẩu, thu hồi, hết hạn và refresh đồng thời | PASS | `DesktopSessionTests`, test cửa sổ quay lại login, `AuthAdministrationTests` có SQL thật. |
| Menu cho Admin, Cashier, Warehouse và gọi API trực tiếp | PASS | WinForms STA đối chiếu các mục, test `auth/me` và API quản trị 401/403. |
| Timeout, 401, 403, 429, 5xx và TLS không tin cậy | PASS | Test HTTP client, TLS âm với loopback thật và HTTPS của gói publish. |
| NFR-06 · Poll không chồng, phân biệt liveness/readiness, mất và phục hồi kết nối | PASS | WinForms STA, `DesktopConnectionTests` và health của bản publish. |
| 1366×768 ở DPI 100% | PASS | T05.2 chạy WinForms thực trên màn hình 1366×768, vùng làm việc 1366×720, DPI 96 ở cả LoginForm và MainForm. Có ảnh từ hai form. |
| Màn hình vật lý 1366×768 và DPI 125%, 150% | BLOCKED | Ở lần thử 125%, Windows và WinForms cùng trả DPI 96 thay vì 120 nên ca dừng ở bước xác minh môi trường. Chưa chạy 150% thật. Ba ca bố cục theo kích thước logic và khả năng đi qua các nút bằng Tab đã đạt. |
| NFR-07/TST-25 · Publish API và Desktop, API cấu hình Deployment | PASS | T05.2 publish lại Windows x64. Probe HTTPS đo `live` và `ready` trả `Healthy`, từ chối chứng chỉ không tin cậy và hostname ngoài SAN. |
| T05-B · HTTPS hai PC, ngắt Internet khi LAN còn, mất/khôi phục LAN | BLOCKED | Chưa có PC thứ hai để chạy TST-22. |
| T05-B · Từ PC client xác minh cổng SQL bị chặn và firewall chỉ cho HTTPS API từ IP đã duyệt | BLOCKED | Cả ba profile firewall đã bật. Rule TCP 1433 vẫn mở rộng và listener SQL vẫn bind mọi giao diện. Cần duyệt kế hoạch và kiểm thử từ các PC LAN. |
| T05-B · Cài Windows Service dưới SCM, tự khởi động, restart và rollback | BLOCKED | `Plan`, `Install -WhatIf` và `Remove -WhatIf` đã thử. Cần máy test đạt điều kiện firewall, chứng chỉ API, tài khoản dịch vụ, quyền SQL và phê duyệt thao tác SCM. |

T05-A đạt khi các dòng PASS phía trên đã kiểm chứng. T05 tổng thể giữ IN PROGRESS đến khi T05-B đạt. T06 được phép phụ thuộc T05-A. T05-B bắt buộc tại T17 và T18. TST-22 phần ghi sổ, idempotency và tra cứu giao dịch, cùng TST-25 phần nâng cấp schema và triển khai đầy đủ, sẽ được nghiệm thu khi các chức năng tương ứng sẵn sàng.

## 7. Nghiệm thu T06

Bộ integration chạy ASP.NET Core TestServer và SQL Server 2022 với TLS trên fixture riêng. Các giao dịch lịch sử dùng bản ghi tổng hợp được tạo trực tiếp trong fixture. Kiểm thử WinForms mở cửa sổ thật với HTTP fixture, có ảnh trong `artifacts/t06-screenshots`. Các phạm vi T06 dưới đây đạt kiểm thử, ghi trong `artifacts/test-results/t06-release.trx` cùng 36 ca hồi quy T01–T05. Tổng cộng 45 PASS, 0 FAIL, 0 SKIP.

| Phạm vi | Kiểm chứng T06 | Phần nghiệm thu theo nhiệm vụ phụ thuộc |
|---|---|---|
| FR-02 / UI-03 / TST-02 | Tạo hàng và nhiều đơn vị, trùng mã/barcode/đơn vị, hệ số không hợp lệ, precision 6, ví dụ 2 × 12 + 3 = 27, nhập barcode bằng bàn phím và Enter, truy vấn tên tiếng Việt, lọc nhóm, phân trang, rowversion và snapshot hệ số trên dòng lịch sử fixture. | Quét bằng thiết bị thật và ghi chứng từ qua luồng bán/mua. |
| FR-03 / UI-04 / TST-03 | Đối tác hai vai trò, tìm theo mã/tên/điện thoại, giữ lịch sử khi ngừng sử dụng, hai bản ghi nợ AR/AP độc lập trên fixture. | Luồng tạo, thanh toán và đối chiếu công nợ phát sinh qua API nghiệp vụ. |
| FR-04 / UI-05 | Danh mục kho, mặc định, bảo vệ kho mặc định đang dùng, tài khoản quỹ tiền mặt/chuyển khoản. | Nhập và ghi sổ đầu kỳ tại T07, quản lý giao dịch ở các nhiệm vụ tiếp theo. |
| Quyền API và WinForms | Từ chối ghi khi chỉ có CatalogRead, kiểm tra CatalogWrite và CostRead, xem chi tiết chỉ đọc, lỗi cạnh trường, mất kết nối và tải lại khi khôi phục hoặc xung đột. | DPI thực 125%/150%, kiểm thử qua LAN và SCM thuộc T05-B. |

## 8. Nghiệm thu T07

Chạy toàn solution với fixture SQL Server 2022 riêng qua TLS, kết quả `artifacts/test-results/t08-preflight.trx` là **80 PASS, 0 FAIL, 0 SKIP**. Các ca import/đầu kỳ dùng dữ liệu giả. Test WinForms dùng HTTP fixture, hình tại `artifacts/t07-screenshots`. Không dùng database nghiệp vụ.

| Phạm vi | Kết quả đã chạy | Phần còn lại |
|---|---|---|
| FR-04 / TST-04 | Preview không ghi ledger/projection, đối chiếu năm dòng mẫu, quỹ 0, trùng sau post, số thập phân và quy đổi, AR/AP cùng đối tác, audit, replay và hai key đồng thời cùng đối tượng. | Chồng đầu kỳ với chứng từ mua/bán qua luồng API nghiệp vụ chưa triển khai. |
| FR-20 / TST-31 | CSV UTF-8, XLSX, mã 0 đầu, sai định dạng, công thức/macro, giới hạn tệp/dòng/giải nén, tám loại danh mục, trùng mã/barcode, thay dữ liệu sau preview và rollback lỗi dòng thứ hai. | Tệp export WESTSOFT chưa có mapping được duyệt. |
| Idempotency và kết nối | Cùng key/payload replay, khác payload 409, hai request import hoặc post cùng key, hai key tranh chấp cùng quỹ. TestServer bỏ phản hồi sau commit, GET xác nhận đã post và retry giữ một ledger, một audit và số dư không đổi. WinForms giữ key sau lỗi phản hồi mô phỏng. | Chưa ngắt LAN thực sau commit. |

Fixture nghiệm thu đối chiếu tồn 10 chai / 400.000 đồng, bình quân 40.000 đồng/chai, phải thu 300.000 đồng, phải trả 500.000 đồng, quỹ tiền mặt 1.000.000 đồng và chuyển khoản 2.000.000 đồng. Gửi lại cùng key giữ nguyên số dư.

## 9. Nghiệm thu T08-FINAL · 21/12/2026

| Ca | Tiêu chí / bằng chứng đã chuẩn bị | Kết quả |
|---|---|---|
| TST-05 | Fixture riêng tồn 10/400.000, quỹ 1.000.000, AP 500.000; mua 10 × 50.000, chi 200.000; test kiểm hóa đơn 500.000, tồn 20/900.000, bình quân 45.000, AP mới 300.000 và tổng 800.000, quỹ 800.000; ledger/document/payment/audit/replay | NOT RUN nghiệp vụ; thử kết nối riêng FAIL trước seed |
| TST-10 | Inject tại DebtItems, CashMovements, IdempotencyRequests; rollback, retry cùng key, ngày lùi | SKIP SQL |
| TST-29 | Hai HTTP client TestServer có điểm đồng bộ; chi 700.000 từ quỹ 1.000.000, một 200 một 409, quỹ 300.000, không partial phía thua | SKIP SQL |
| TST-09/27/28 | Mất phản hồi sau commit thật; replay/mismatch, hai key, rowversion, nhiều đơn vị, midpoint, snapshot khi đổi tên/ngừng hàng | SKIP SQL |
| T07-B mua | Lô preview stock/AP độc lập trước mua qua API, post lô cũ 409, ledger và projection giữ nguyên; cash preview bị chặn khi đã sử dụng; quỹ chưa có đầu kỳ không được chi nên ca cash stale chỉ do mua chưa tách riêng | SKIP SQL; T07-B tổng thể BLOCKED |
| UI-07 | WinForms STA, danh sách/nháp/posted, mở dialog, quyền menu, post xác nhận, retry cùng key sau lỗi HTTP mô phỏng, khóa sửa/ghi | PASS phần tự động với HTTP fixture |
| NFR-05/06 | Nhập thực barcode, đơn vị/chiết khấu, Tab/Enter, 401/403/409/422 và DPI thực, Desktop HTTPS + SQL | NOT RUN đầy đủ |
| Publish | API và Desktop Windows x64 | PASS tạo gói; probe HTTPS startup FAIL |

Regression `artifacts/test-results/t08-full-final.trx`: 70 PASS, 0 FAIL, 27 SKIP. SQL thực không có evidence nghiệm thu mới. SQL connectivity riêng `t08-sql-connectivity.trx` FAIL; giữ Encrypt=True/TrustServerCertificate=False. Lượt regression đầu `t08-full-initial-final.trx` có 8 FAIL: bảy lỗi Event Log trên môi trường hạn chế và một lỗi editor đã sửa. Ảnh WinForms thật có HTTP giả lập trong `artifacts/t08-screenshots/`; không coi là bằng chứng Desktop nối SQL thực. T08 chưa DONE.

## 10. T08-VERIFY · chẩn đoán ngày 21/12/2026

| Phép kiểm | Kết quả mới |
|---|---|
| DNS, SQL service, socket TCP 52246 | PASS (không chứng minh SQL/TLS) |
| SQLCMD -E -N / ODBC | FAIL trước SELECT: SQLSTATE 08001, native -2146893042 / 0x8009030E, no credentials |
| PFX tạm mặc định / Kestrel | FAIL CryptographicException 0x80090010, Access denied; EventLog Win32Exception 5 che lỗi startup |
| Publish dùng cert localhost đã có, CurrentUser/My | PASS khởi động/bind HTTPS loopback; curl TLS handshake FAIL 0x8009030E |
| Read-only fixture precheck | FAIL kết nối T03, không seed hoặc test ghi |
| TST-05/10/29 và TST-09/27/28 | NOT RUN nghiệp vụ mới; 13 SKIP lịch sử PurchaseSqlTests trong full-final (Theory bị skip theo phương thức) |
| T07-B phần mua | NOT RUN SQL mới; BLOCKED |
| UI-07 HTTPS/SQL thật | NOT RUN; không dùng ảnh HTTP fixture cũ làm bằng chứng |

Kết quả lịch sử 70 PASS/0 FAIL/27 SKIP và preflight 80/0/0 được đọc lại từ TRX; danh sách tên/lý do từng SKIP, PASS và các lỗi tại `artifacts/test-results/t08-verify-baseline-inventory.md`. T08 vẫn IN PROGRESS. TST-10 còn cần đối chiếu trực tiếp DocumentCounters trước/sau rollback cùng các assertion hiện hữu. Không tạo `t08-verified-final.trx` giả; chạy script README trực tiếp trên Windows sau xác nhận môi trường, sau đó bổ sung kiểm thử HTTPS và UI vật lý.

## 11. T04 fixture recovery · 21/12/2026

Kết quả thực từ Windows trực tiếp (TRX cũ được giữ): `t08-verified-purchase.trx` 16 PASS, 0 FAIL, 0 SKIP; `t08-verified-final.trx` 99 PASS, 1 FAIL, 0 SKIP. Lỗi duy nhất là `AuthAdministrationTests.AuthAndAdministrationUseSqlServerPermissionsAndSessionState` (HTTP 401 tại login admin). Tạo fixture Auth sạch từ baseline và cho test tự bootstrap admin bằng mật khẩu người vận hành chọn; không đọc hoặc sửa hash cũ. Chạy Auth riêng trước rồi purchase và full regression; các TRX mới có timestamp. Chưa có kết quả chạy thật sau thay đổi script; script được kiểm cú pháp và luồng SQL bằng mock, không tính là nghiệm thu SQL. T08 vẫn IN PROGRESS vì Auth regression và HTTPS/Desktop thực chưa hoàn tất.

## 12. T08-VERIFY · kết quả hồi quy Windows 21/12/2026

Bằng chứng mới từ PowerShell trực tiếp và XML TRX trong `artifacts/test-results/` (giữ nguyên TRX lịch sử):

| TRX | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| `t04-auth-20261221_203434_420.trx` | 3 | 0 | 0 |
| `t08-verified-purchase-20261221_203434_420.trx` | 16 | 0 | 0 |
| `t08-verified-final-20261221_203434_420.trx` | 100 | 0 | 0 |

SQL/TLS: `Tuan-Vi\MSI`, TCP / TRUE / NTLM, fixture Auth mới sạch và các fixture T03/T06/T07 đạt precheck. Auth 401 không tái diễn sau bootstrap trên fixture mới. Các số dưới đây được xác nhận bằng assertion của test PASS (không phải truy vấn thủ công mới):

| Ca | Kết quả |
|---|---|
| TST-05 | PASS: tổng 500.000; tồn 10 → 20, giá trị 400.000 → 900.000, bình quân 45.000; AP 500.000 → 800.000 (phát sinh 300.000); quỹ 1.000.000 → 800.000; payment liên kết hóa đơn, không allocation AP cũ, đối chiếu ledger và audit/idempotency. |
| TST-10 | PASS 3 điểm inject DebtItems/CashMovements/IdempotencyRequests; tồn/quỹ không đổi khi rollback, nháp/payment chưa posted, không ledger/AP/audit/idempotency dở dang, retry cùng key đạt; ngày lùi bị chặn. Chưa assert riêng DocumentCounters. |
| TST-29 | PASS: hai HTTP client TestServer đồng bộ phát request trên SQL thật; một 200, một 409; quỹ còn 300.000, chỉ một stock movement mua; nháp thua không posted, không cash/debt/audit dở dang. |
| Idempotency/concurrency | PASS: mất phản hồi sau commit, retry, payload mismatch, hai key cùng nháp, stale draft, cùng hàng nhiều giao dịch, snapshot/quyền theo scope test. |
| T07-B mua | PASS stock/AP overlap; cash kiểm theo giới hạn tại mục 9, bán chưa chạy. T07-B tổng thể BLOCKED. |
| HTTPS publish và UI-07 thực | Chưa nghiệm thu mới. Cần health/login/draft/post/lookup qua HTTPS thực và thao tác Desktop với fixture SQL, ảnh thực. |

T08 IN PROGRESS; regression 100/100 không thay thế tiêu chí nghiệm thu publish/Desktop và assertion counter còn thiếu.

### Bổ sung nghiệm thu HTTPS publish (21/12/2026)

4/4 PASS theo log Windows trực tiếp do chủ dự án cung cấp (`artifacts/test-results/t08-https-probe-owner-20261221_205130_048.txt`): health live/ready trên fixture, client mặc định từ chối CA tạm, client từ chối hostname ngoài SAN. Probe không xác minh auth hoặc thao tác mua; UI-07 thật chưa đạt nghiệm thu. TST-10 mới thêm assert snapshot toàn bộ DocumentCounters và số MH/PC khi retry, cần TRX mới từ SQL Server. Không thay thế bằng chứng regression 100/100 trước bổ sung assert.

### Bổ sung cô lập fixture SQL test (21/12/2026)

Lượt `20261221_205308_187` Auth 3/3 PASS, Purchasing SQL 16/16 PASS, full regression 99 PASS / 1 FAIL / 0 SKIP. Lỗi DebtItems xảy ra tại assertion sau retry: MH và PC đúng, counter SD loại 8 do đầu kỳ thay đổi thêm một. Nhóm test T07/T08 dùng chung fixture/store và trước đây có thể chạy song song giữa class. Xếp ba class test có thể ghi fixture này vào cùng xUnit collection; không bỏ assertion counter và không tuần tự hóa các request cạnh tranh trong TST-29 hay kiểm thử concurrency khác. Build sạch, cần TRX Windows mới để xác nhận regression. Các TRX trước giữ nguyên.

### Bổ sung test audit có phân trang khi tái sử dụng fixture T04 (21/12/2026)

`t04-auth-20261221_210113_673.trx`: 2 PASS / 1 FAIL / 0 SKIP; test SQL Auth đã qua login nhưng assertion audit ở trang đầu không tìm marker mới. Test clock cố ý tiến tới tương lai khi thử hết hạn session, các log lịch sử có thể đứng trước log mới theo thứ tự API và vượt 50 bản ghi. Test sửa duyệt tất cả trang, xác minh metadata/count, đúng một marker/action/entity, actor và correlation ID. Settings được khôi phục trong finally. Không xóa log và không sửa production code. Build sạch; cần chạy lại regression Windows trên fixture hiện tại, giữ TRX đã FAIL.

### Kết quả regression cuối sau cô lập fixture và phân trang audit (21/12/2026)

| TRX | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| `t04-auth-20261221_210418_394.trx` | 3 | 0 | 0 |
| `t08-verified-purchase-20261221_210418_394.trx` | 16 | 0 | 0 |
| `t08-verified-final-20261221_210418_394.trx` | 100 | 0 | 0 |

Đã kiểm XML TRX: TST-10 bao gồm assert toàn bộ counter trước/sau rollback và số MH/PC đúng khi retry, cả 3 điểm inject PASS trong full regression. Auth SQL PASS. Probe publish HTTPS live/ready/negative TLS 4/4 trước đó đạt; cần kiểm WinForms qua publish HTTPS mặc định trust, login, draft, posted và nghiệp vụ/lỗi UI-07 thực bằng script README mục G. Không đánh dấu DONE chỉ vì regression qua.

### Desktop publish HTTPS thực — happy path TST-05 (21/12/2026)

Fixture Auth QA riêng, WinForms publish, HTTPS localhost:57770, không dùng HTTP fixture giả lập. Đăng nhập, danh sách, tìm barcode bằng nút Tìm hàng, chọn NCC/kho/quỹ, thêm dòng 10 chai × 50.000, lưu và mở nháp #2, xác nhận ghi sổ, tra cứu chứng từ `MH-2026-000002` và phiếu chi `PC-2026-000001`, khóa chỉnh sửa Posted: PASS theo quan sát UI.

| Đối chiếu | Trước | Sau |
|---|---:|---:|
| Tồn (chai) | 10 | 20 |
| Giá trị tồn (đ) | 400.000 | 900.000 |
| Quỹ (đ) | 1.000.000 | 800.000 |
| AP đầu kỳ riêng (đ) | 500.000 | 500.000 |
| AP phát sinh trên hóa đơn (đ) | 0 | 300.000 |

Lô `SD-2026-000001`, UI báo sổ và số dư khớp; tổng AP 800.000 và giá vốn 45.000 được xác minh trong TST-05 SQL, không phải truy vấn riêng UI. Màn hình 1920×1032, chưa đo DPI. Lỗi DataGridViewComboBoxCell value is not valid khi automation set đơn vị, cần thử dropdown vật lý; CK nhập chưa đổi được qua automation, chưa PASS. Còn kiểm CK %/tiền và mở lại, Enter/Tab, lỗi 401/403/409/422, mất phản hồi thực và 1366×768/DPI; chưa lưu được file PNG ảnh thật. Không coi kết quả happy path là toàn bộ nghiệm thu UI-07.

### T08-UI-FINAL — bổ sung ca kiểm tra (21/12/2026)

| Phạm vi | Bằng chứng hiện tại |
|---|---|
| Binding, quy đổi, snapshot, thay hàng | WinForms STA 5/5 chung với các ca dưới. Dùng editing ComboBox với ID long (không set chuỗi caption vào cell). 2 thùng = 20 chai, gross 500.000, payload đơn vị đúng; nhiều dòng, thay hàng, inactive, snapshot Posted. |
| Chiết khấu | Preview 500.000, CK10%=50.000, total=450.000, paid=200.000, AP=250.000. Đổi %/tiền, số lượng, CK0/100, 101 invalid; lưu/reload amount cố định. HTTP fixture xác minh payload, không thay cho SQL mới. |
| UI lỗi/recovery | 403/422/409, khóa cho tới tra cứu; ca mất phản hồi post + retry key, chỉ đọc Posted. Không coi mất phản hồi giả lập là ngắt mạng vật lý. UI 401 cụ thể và timeout vật lý chưa nghiệm thu. |
| JWT thật, SQL | Thêm AuthSqlFact `PurchaseUsesRealJwtPermissionsActorAndRevocation` dùng AuthFactory thật, fixture Auth riêng, kiểm Admin/Warehouse/Cashier, revoke, audit, giá vốn không lộ, 2 thùng/20 chai; chờ TRX mới. |
| Vật lý | Cần 1366×768/DPI 100%, dropdown/keyboard CK/barcode Enter/Tab/Shift+Tab, tìm mã/tên, tên đầy đủ, PNG theo danh sách chủ dự án + JSON DPI. 125%/150% theo khả dụng, nếu chưa đạt chuyển T05-B/T16. |

TRX UI `artifacts/test-results/t08-ui-final-20261221_214131_989.trx` 5 PASS/0 FAIL/0 SKIP; build Release 0 error/0 warning, Desktop publish x64 đạt. 100/100 timestamp 210418 là baseline trước sửa, không phải regression build UI mới. Không đánh dấu T08 DONE.


### Regression T08-UI-FINAL — 22/12/2026

| TRX (artifacts/test-results) | PASS | FAIL | SKIP |
|---|---:|---:|---:|
| `t04-auth-20261222_115006_337.trx` | 4 | 0 | 0 |
| `t08-verified-purchase-20261222_115006_337.trx` | 16 | 0 | 0 |
| `t08-verified-final-20261222_115006_337.trx` | 103 | 0 | 0 |

XML xác nhận cả ca mới JWT thật, typed dropdown/snapshot, discount preview/save đều PASS. AuthFactory + SQL fixture thật kiểm Admin/Warehouse/Cashier, actor audit, không lộ giá vốn, token revoke và quy đổi 2 thùng × 10, hai hóa đơn CK10%, tổng tồn 30 chai / 900.000. TST-05 (20 chai/900.000, AP 800.000, quỹ 800.000), TST-10 cả ba điểm inject + counter, TST-29, post đồng thời và idempotency, T07-B stock/AP đều PASS theo assertion SQL. T07-B cash giữ giới hạn đã nêu, toàn thể vẫn BLOCKED. 5/5 UI thuộc regression; HTTP fixture không thay bằng chứng Desktop HTTPS thực. Chưa có 5 PNG thực yêu cầu trên bản publish mới; nghiệm thu vật lý và UI 401 còn mở. T08 chưa DONE.


### T08-UI-FINAL — đối chiếu ảnh nháp #15 (22/12/2026)

Ảnh do chủ dự án cung cấp, kích thước ảnh 1366×768, hiển thị 12:13 ngày 22/12. Hóa đơn #15 Nháp: 2 Thùng, SL cơ sở 20, đơn giá mua 250.000 đ, tiền hàng 500.000 đ, CK số tiền 50.000 đ (10%), tổng/Sau CK 450.000 đ, thanh toán 200.000 đ, phải trả 250.000 đ, quỹ đã chọn. PASS quan sát cho các giá trị UI này và trạng thái nháp sạch (Lưu nháp disabled, Ghi sổ enabled, tổng Server). Không có lỗi hiện trên ảnh. Không suy ra DPI từ kích thước ảnh. Chưa xác minh thao tác vật lý, CK nhập theo %, chuỗi lưu/mở lại, tooltip tên dài, UI 401/lỗi mạng, post/ledger của #15 hoặc đủ 5 PNG/JSON từ script. Không dùng ảnh nháp để kết luận đã tăng tồn/giảm quỹ/tăng AP. T08 IN PROGRESS; không ghi sổ #15 chỉ để lấy bằng chứng vì hàng QA08-2121 đã dùng trong ca trước. Khi post ca mới, chuẩn bị đối tượng QA mới và đối chiếu số dư trước/sau.


### T08-UI-FINAL — Desktop publish thực ngày 22/12/2026 (Computer Use)

| Ca | Kết quả |
|---|---|
| Mở lại nháp #15 từ danh sách, tra cứu | PASS: server 2 Thùng/20 cơ sở, 500.000 - 50.000 = 450.000, paid200.000, AP250.000. |
| Preview CK số tiền và chặn ghi khi dirty | PASS: thử CK40.000 (8%), tổng460.000, AP260.000; Ghi sổ disabled. Tra cứu và bỏ thay đổi chưa lưu của agent, số server gốc được khôi phục. |
| Tìm mã/tên hàng tiếng Việt | PASS bằng nút Tìm hàng: mã QA08-2121-SP và tên một phần đều trả chính xác một hàng. Chưa xác minh Enter/barcode/Tab. |
| Xem chứng từ Posted có CK | PASS quan sát MH-2026-000010: 2 Thùng/20, CK10%, 450.000, mua chịu; trường sửa, thêm/bỏ dòng, Lưu nháp và Ghi sổ bị khóa. Chứng từ đã có, không phải post mới. |
| Dropdown và phím | Chưa xác minh: menu Chai/Thùng và tỷ lệ CK mở được, nhưng click chọn/Enter qua công cụ cửa sổ cha không commit; tool có lỗi target/cache. Không quy kết lỗi ứng dụng khi chưa tái hiện bằng thao tác người dùng. |
| Tạo/post ca QA mới, ledger | NOT RUN trong lượt này, giữ nguyên nháp #15; danh sách 15 hóa đơn trước/sau. |
| DPI 1366×768, ảnh/JSON, UI 401/timeout | Chưa nghiệm thu; quan sát vùng chính 1920×1032, không suy ra DPI; ảnh nhật ký công cụ không phải bộ PNG/JSON. |

Không chạy lại regression 103/103 khi Desktop đang dùng fixture. Không sửa mã hoặc ghi dữ liệu QA mới. T08 IN PROGRESS.


## 13. T08 — FINAL ACCEPTANCE · 22/12/2026

| Phép nghiệm thu | Trạng thái | Bằng chứng/giới hạn |
|---|---|---|
| Đổi đơn vị Chai/Thùng, 2 → 20 cơ sở | PASS (owner vật lý) | Chủ dự án xác nhận 22/12, không xuất hiện lỗi. Không phải automation. |
| CK % 10 và totals 450.000 | PASS (owner vật lý) | Chủ dự án xác nhận; CK tiền và reload đã PASS quan sát Desktop 12:37–12:41. |
| Tab/Shift+Tab/Enter, tooltip tên đầy đủ | PASS (owner vật lý) | Chủ dự án xác nhận thao tác chung. Không đồng nhất Enter chung với barcode Enter. |
| Barcode + Enter tìm đúng hàng | NOT RUN riêng | Đã tìm mã/tên bằng nút; cần thử barcode mới như README I. |
| Regression SQL/JWT/WinForms | PASS kế thừa | 103/103, Auth 4/4, Purchasing 16/16, 0 FAIL/SKIP, TRX `20261222_115006_337`; không sửa production source, không chạy lại. |
| HTTPS publish login/list/lookup/readonly | PASS lịch sử/thực | Probe 4/4, #15 mở/tải lại; Posted MH-2026-000010 khóa sửa. Ca 21/12 post thật nhưng bản trước UI-FINAL. |
| Desktop mới tạo/lưu/mở/post/tra cứu một giao dịch QA mới | NOT RUN | Không có Desktop mở trong lượt hiện tại. Không post nháp #15 hay chứng từ cũ. |
| SQL đối chiếu mới: before/draft/posted/lookup | BLOCKED (môi trường), NOT RUN nghiệp vụ | Helper đọc-only dừng trước SELECT do ODBC Schannel no credentials; không có 4 JSON thật. Mock 5/5 (gồm recovered) chỉ là test helper. |
| Số dư, ledger, audit, counters, idempotency ca mới | NOT RUN | Kỳ vọng stock 10/400.000 → 30/850.000; AP 500.000 → 750.000; cash1.000.000 →800.000; đúng một movement từng ledger, audit, idempotency, MH/PC tăng 1; lookup bất biến. TST-05/10/29/replay SQL lịch sử PASS, không thay snapshot mới. |
| UI 401 | NOT RUN | JWT revoke/401 test server PASS lịch sử, chưa quan sát GUI hết phiên. README I hướng dẫn fixture QA riêng. |
| UI timeout/recovery thật | NOT RUN | 5 ca STA HTTP fixture và mất phản hồi sau SQL commit PASS lịch sử; chưa thực hiện timeout/recovery Desktop publish an toàn. |
| 5 PNG/JSON và 1366×768 / 96 DPI | NOT RUN, 0/5 | Script verify chạy thật báo thiếu; mock metadata chỉ kiểm helper. Ảnh chat 1366×768 không chứng minh DPI. Cần xem từng ảnh. |

Không có FAIL mới về chức năng ứng dụng; blocker môi trường và các ca NOT RUN nêu trên. Giữ T08 IN PROGRESS, T05-B/T07-B BLOCKED, T09 TODO. Khi có đủ chứng cứ chạy mới, đối chiếu bốn JSON giao dịch, JSON recovered sau timeout và năm ảnh/metadata cùng kết quả UI 401/timeout/barcode; không đánh dấu DONE chỉ dựa xác nhận vật lý ở mục đầu hoặc regression. Không ghi dữ liệu nghiệp vụ, không đổi cấu hình hệ thống.


## Quy định kiểm thử màn hình theo yêu cầu chủ dự án

1366 × 768 là môi trường tham chiếu tương thích. Kiểm thử thường xuyên dùng môi trường hiện có, kiểm tra thay đổi kích thước cửa sổ, bố cục theo vùng làm việc khả dụng và DPI Windows; không bắt buộc nhà phát triển đổi độ phân giải màn hình. Trước phát hành, bổ sung kiểm thử tương thích toàn bộ môi trường màn hình, bao gồm các cấu hình DPI và độ phân giải thực còn thiếu; ghi kết quả và điều kiện thực tế, không coi cấu hình chưa chạy là PASS. Các bảng và biên bản trước đây phản ánh kết quả lịch sử, không yêu cầu lặp lại việc đổi độ phân giải trong từng lần kiểm thử thường xuyên.

## 14. T08 · Đối chiếu nghiệm thu ngày 22/12/2026

Fixture `SalesManagement_T04_AUTH_20261221203207642`, ca `QA08-FINAL-20261222191554`.

| Tiêu chí | Kết quả | Bằng chứng |
|---|---|---|
| Barcode Enter, Thùng/Chai, chiết khấu, Tab/Shift+Tab/Enter, tooltip | PASS | Chủ dự án xác nhận thao tác Desktop thực. |
| Desktop HTTPS tạo nháp, ghi sổ, tra cứu | PASS | ID 16, `MH-2026-000011`, phiếu chi `PC-2026-000002`. |
| SQL before/draft/posted/lookup/recovered | PASS | 5 JSON `artifacts/test-results/t08-final-QA08-FINAL-20261222191554-{before,draft,posted,lookup,recovered}.json`. Tồn 30 chai/850.000 đ, AP 750.000 đ, quỹ 800.000 đ, giá mua cuối 22.500 đ. Ledger, audit, idempotency và counter đạt. Prefix before-FAIL là lượt lịch sử trước khi đủ số dư đầu kỳ. |
| Timeout và phục hồi GET | PASS | Chủ dự án xác nhận thông báo timeout và tra cứu lại thành công. JSON recovered khớp lookup và không có ghi sổ trùng. |
| Năm ảnh và metadata | PASS | Các cặp `artifacts/t08-screenshots/t08-real-purchase-{list,unit-conversion,discount,draft,posted}.{png,json}` đủ và đã xem trực quan. 1366 × 768, 96 DPI, Scale 100%, vùng làm việc 1366 × 720. Ảnh list và posted thay thế đều rõ. Các bản backup vẫn là bằng chứng lịch sử. |
| Hồi quy SQL/Auth/WinForms | PASS | Bộ TRX `20261222_115006_337` ghi nhận 103/103, Auth 4/4, Purchasing 16/16. |
| HTTPS publish | PASS | `artifacts/test-results/t08-https-probe-owner-20261221_205130_048.txt` ghi nhận 4/4. Desktop giao dịch ID 16 cũng chạy qua HTTPS. |
| Desktop 401 do thu hồi phiên | NOT RUN | Đã rà soát mã JWT/refresh, cần chạy ca Desktop theo README mục J. |

Nháp #15 trình diễn quy đổi, chiết khấu và mở lại nháp. Ảnh danh sách xác nhận #15 còn Nháp. ID 16 là giao dịch riêng dùng nghiệm thu ghi sổ. T08 **IN PROGRESS**. T05-B và T07-B **BLOCKED**. T09 **TODO**.

## 15. T08 · FINAL CLOSEOUT ngày 23/12/2026

Fixture `SalesManagement_T04_AUTH_20261221203207642`, API `https://localhost:57757`. T08 **IN PROGRESS**.

| Hạng mục | Kết quả | Nguồn |
|---|---|---|
| Health live/ready, Admin API login, tạo QA Warehouse, đổi mật khẩu, đăng nhập Desktop và mở mua hàng | PASS | Xác nhận chủ dự án. |
| Vô hiệu hóa QA ID 20 | PASS | Chủ dự án xác nhận PATCH trả đúng ID, username và `isActive=false`. Tài khoản vẫn vô hiệu hóa. |
| Desktop về LoginForm, giữ URL/username, xóa mật khẩu, đăng nhập lại và tra cứu `MH-2026-000011` | PASS | Xác nhận chủ dự án và ba ảnh đã xem trong phiên. |
| Phiên Desktop Admin đầu còn hoạt động, danh sách giữ 16 hóa đơn | PASS | Xác nhận chủ dự án. |
| HTTP theo README J, gồm GET trước/sau, refresh, Admin và cờ access token còn hạn | NOT RUN | Chưa có kết quả probe hoặc log tương quan. Thông báo Desktop chỉ xác nhận hành vi UI. |
| Lưu ba ảnh gốc của ca thu hồi | NOT RUN | Chờ file gốc. Thư mục đích `artifacts/t08-screenshots/t08-revocation-20261223/`. |
| Hết hạn phiên tự nhiên | NOT RUN | Ca riêng, ngoài quy trình thu hồi theo mục J. |
| Barcode Enter, quy đổi đơn vị, chiết khấu, bàn phím, tooltip, Desktop HTTPS giao dịch ID 16 và timeout/phục hồi | PASS | Bằng chứng mục 14. |
| Hồi quy, Auth, Purchasing, HTTPS publish, SQL transaction và ảnh nghiệp vụ | PASS | Giữ 103/103, 4/4, 16/16, 4/4, 5/5 snapshot và 5/5 cặp PNG/JSON theo mục 14. |

Launcher QA chuyển stdout/stderr API vào `Stream.Null`. Không tìm thấy log tương quan hoặc kết quả probe tại thời điểm đối chiếu. Lần kiểm tra lại health không kết nối được cổng 57757. Nếu phải chạy lại mục J, ghi rõ lần chạy mới và dùng tài khoản QA riêng. Lưu kết quả HTTP đã lọc, thời điểm và các ảnh gốc. [Biên bản closeout](artifacts/test-results/t08-final-closeout-20261223.md).

## 16. T08 · Kiểm chứng HTTP thu hồi phiên

| Tiêu chí | Trạng thái | Bằng chứng |
|---|---|---|
| Desktop ngày 23/12/2026 | PASS | Đã đọc trực quan 3/3 ảnh gốc trong thư mục thu hồi phiên. Biên bản lưu tên và SHA-256 từng ảnh. |
| Probe HTTP mục J trên API HTTPS publish | PASS | QA ID 22, GET trước 200, GET sau 401, refresh 401, Admin sau 200, access token còn hạn trước/sau, QA đã vô hiệu hóa. [Kết quả thật](artifacts/test-results/t08-revocation-http-probe-20261223.json). |
| Bộ HTTP mở rộng của script mới | NOT RUN | Hồ sơ QA ID 22 còn thiếu mã HTTP riêng của live/ready, Admin login, PATCH và Admin đọc mua hàng sau thu hồi. |
| PowerShell parse và guard | PASS | 0 lỗi cú pháp. Từ chối `SalesManagement` và URL HTTP trước khi gọi API. |
| Mock verifier | PASS 4/4 | Luồng chuẩn, GET sau trả 403, mất phản hồi tạo QA và snapshot thay đổi. Mock kiểm cleanup và báo cáo không chứa secret thử. |
| Đối chiếu dữ liệu nghiệp vụ trước/sau probe mới | NOT RUN | Chờ snapshot SQL thật của cùng lần probe. |
| Bộ bằng chứng kế thừa | PASS | Kiểm lại 17 file mã/test trùng checkpoint hồi quy, TRX 103/103, Auth 4/4, Purchasing 16/16, HTTPS 4/4, SQL 5/5 và bộ PNG/JSON nghiệp vụ 5/5. |

Contract trả 201 khi tạo người dùng, 204 khi đổi mật khẩu bắt buộc, 200 khi đọc mua hàng hoặc vô hiệu hóa QA thành công và 401 cho cả GET bằng access token cũ lẫn POST refresh sau thu hồi. Probe kiểm tra phiên Admin tiếp tục đọc mua hàng với cùng access token sau thu hồi QA. Ca hết hạn phiên tự nhiên nằm ngoài tiêu chí của probe thu hồi. T08 **IN PROGRESS** đến khi có probe thật đạt đầy đủ và dữ liệu nghiệp vụ trước/sau khớp. T05-B và T07-B **BLOCKED**. T09 **TODO**. [Biên bản và ảnh gốc](artifacts/test-results/t08-final-closeout-20261223.md).

## 17. T08 · Nghiệm thu cuối ngày 23/12/2026

**T08 DONE ngày 23/12/2026.** Kết hợp ca Desktop QA ID 20 có 3/3 ảnh gốc và lượt HTTP/SQL QA ID 23 độc lập theo mục J. Lượt QA ID 23 đạt HTTP 15/15, kiểm tra 8/8 và đối chiếu 13/13 bảng SQL trước/sau. Access token và refresh token còn hạn đều bị thu hồi, phiên Admin tiếp tục hoạt động. Hết hạn tự nhiên **NOT RUN**. [Biên bản nghiệm thu](artifacts/test-results/t08-final-acceptance-20261223.md).

| Nhóm bằng chứng | Kết quả | Đối chiếu |
|---|---|---|
| Regression, Auth, Purchasing SQL | PASS 103/103, 4/4, 16/16 | TRX `20261222_115006_337`, 17/17 file mã/test trùng checkpoint. |
| HTTPS publish, snapshot giao dịch mua, ảnh nghiệp vụ | PASS 4/4, 5/5, 5/5 | Bằng chứng mục 14. |
| Desktop QA ID 20 | PASS 3/3 ảnh gốc | LoginForm sau thu hồi, đăng nhập lại và tra cứu thành công. |
| API HTTPS publish QA ID 23 | PASS 15/15 HTTP, 8/8 checks | [JSON](artifacts/test-results/t08-revocation-20261223_140056_585_2676e9833e344ea18a4235381795fbce.json) và [Markdown](artifacts/test-results/t08-revocation-20261223_140056_585_2676e9833e344ea18a4235381795fbce.md). |
| SQL fixture QA ID 23 | PASS 13/13 bảng | Số dòng và SHA-256 trước/sau khớp. Cleanup PASS, cả ba trường lỗi null. |
| HTTP dự phòng của QA ID 23 | NOT RUN | RecoveryAdminLogin, CleanupInspectQa, CleanupDisableQa. |
| Hết hạn phiên tự nhiên | NOT RUN | Ca độc lập với thu hồi phiên trước hạn. |

Giữ probe lịch sử QA ID 22 và báo cáo FAIL ApiFixtureBinding. T05-B **BLOCKED** do nghiệm thu LAN hai PC, Windows Service/SCM và DPI 125%/150% còn mở. T07-A **DONE**. T07-B **BLOCKED** đến khi nghiệm thu tích hợp T09. T09 **TODO**, chờ chủ dự án phê duyệt.

## 18. T09 · Nghiệm thu backend ngày 23/12/2026

| Phạm vi | Kết quả | Bằng chứng |
|---|---|---|
| TST-06/07/27 | PASS | Bán 4 chai trị giá 240.000 đ, vốn 180.000 đ, thu 180.000 đ, AR 60.000 đ. Kiểm quy đổi, midpoint, phần dư, khuyến mại, bán hết và kiểm precision. |
| TST-08/09 | PASS | Tranh tồn, cùng key, mismatch và mất phản hồi sau commit. |
| TST-10 | PASS | Ba điểm lỗi, đối chiếu rollback cả counter và retry cùng key; kiểm ngày lùi và validation. |
| TST-28 và JWT | PASS | Stale ở context độc lập, Posted bất biến, quyền/actor audit, CostRead và tồn khả dụng. |
| T07-B | PASS | API JWT và SQL TLS thật. Cùng khóa stock từ đầu kỳ, mua tới bán; ngăn ghi lô stale sau thay đổi AR/quỹ. |
| UI-06 | NOT RUN | Sau khi chủ dự án thẩm định backend. |

Hồi quy mua kiểm tra preview stock/AP phát sinh trước khi mua và bị từ chối sau mua. T09 kiểm tra preview AR/quỹ bị từ chối 409 sau bán qua API JWT. Ca toàn tuyến API mở đầu kỳ 10 chai/400.000 đ, mua nợ thêm 10 chai/500.000 đ rồi bán 4 chai/240.000 đ thu 180.000 đ. Tồn cuối 16 chai/720.000 đ, AP 500.000 đ, AR 60.000 đ, quỹ 180.000 đ và ledger khớp. Quỹ chưa có đầu kỳ không thể chi mua; tác động thu tiền làm preview quỹ cũ mất hiệu lực đã được kiểm qua bán.

Build Release 0 warning, 0 error. SQL Server fixture `SalesManagement_T04_T09_20261223142027772` qua TCP/TLS đạt 13/13. Hồi quy với SQL đạt 103/103, 0 FAIL/SKIP. Hồi quy không cấu hình SQL đạt 72 PASS, 28 SKIP. [Báo cáo backend](artifacts/test-results/t09-backend-acceptance-20261223.md), [TRX T09](artifacts/test-results/t09-sales-sql-20261223_142027_787_644204be813c4167951907e11c6fdf7f.trx) và [TRX hồi quy](artifacts/test-results/t09-regression-sql-20261223_141650_239.trx).

## 19. T09 · Kiểm thử UI-06

WinForms STA dùng HTTP fixture cho các nhóm ca bên dưới. Desktop publish HTTPS dùng fixture SQL riêng với seed và snapshot kiểm chứng. [Hướng dẫn thật trên Windows](scripts/T09-DESKTOP-QA.md).

| Nhóm ca | Nội dung kiểm tra tự động | Desktop HTTPS/SQL |
|---|---|---|
| 1–4 | Danh sách, tìm/lọc, phân trang, mở chi tiết, khách lẻ/khách có danh mục, barcode Enter, dropdown ID kiểu long, quy đổi và nhiều dòng | NOT RUN |
| 5–8 | Tồn khả dụng theo tổng lượng cơ sở, cảnh báo thiếu tồn, CK %/tiền, khuyến mại, thu đủ/một phần/bán chịu, chặn khách lẻ trả thiếu | NOT RUN |
| 9–10 | Tạo/mở/sửa nháp và rowversion, chặn post khi chưa lưu, xác nhận ghi sổ, tra cứu, Posted chỉ đọc | NOT RUN |
| 11–13 | 401/403/409/422, mất phản hồi, cùng key khi retry, quyền menu và cột giá vốn | NOT RUN |
| 14 | Phím, tooltip, vùng chứa nút sau thay đổi kích thước với WinForms STA | NOT RUN |
| TST-06 | Backend kiểm chênh lệch quỹ, AR, stock và giá vốn trên SQL TLS, giai đoạn A/B đã đạt | NOT RUN trên Desktop publish |

TST-06 chuẩn bắt đầu 20 chai/900.000 đ. Bán 4 chai × 60.000 đ, thu 180.000 đ, AR +60.000 đ, doanh thu thuần 240.000 đ, giá vốn 180.000 đ, lãi gộp 60.000 đ, tồn 16 chai/720.000 đ. Đối chiếu năm snapshot kiểm provenance đầu kỳ, chứng từ, payment, ledger, audit, counter và idempotency. PNG WinForms fixture ghi hình controls tự động. PNG vật lý và metadata monitor/working area/DPI bổ sung khi chạy Windows thực.

WinForms STA **15/15 PASS**, hồi quy Release trên fixture QA SQL TCP/TLS **131/131 PASS** gồm cả `SalesSqlTests`. Hai lượt không có FAIL/SKIP. Giao diện kiểm Tab/Shift+Tab, F2/F3, barcode Enter, Ctrl+S, Ctrl+Enter và mặc định **Không** trong hộp xác nhận. Sáu PNG fixture gồm bố cục 670 × 500. [TRX STA](artifacts/test-results/t09-winforms-ui06-20261223_214003_301/ui06.trx), [TRX hồi quy](artifacts/test-results/t09-ui06-regression-20261223144134841.trx), [biên bản](artifacts/test-results/t09-ui06-stage-c-20261223.md).

## 20. T09 · Desktop Final Acceptance ngày 24/12/2026

Ca `QA09-FINAL-20261224124445`, fixture `SalesManagement_T04_T09_20261224124445196`, Windows x64 build 26200, .NET SDK 10.0.405. Chạy API và Desktop từ bản publish Release của working tree đã đối chiếu checkpoint giai đoạn C.

| Hạng mục | Kết quả | Bằng chứng |
|---|---|---|
| Bootstrap fixture mới | PASS 1/1 | Guard đúng SQL instance, TCP mã hóa, cơ sở dữ liệu QA mới, schema 35 bảng/5 view và dữ liệu gốc rỗng. [TRX bootstrap](artifacts/test-results/t09-desktop-auth-SalesManagement_T04_T09_20261224124445196.trx). |
| API HTTPS và khởi chạy Desktop publish | PASS | Live/ready qua trust mặc định của Windows, kiểm PID sở hữu cổng và SQL TCP/TLS. [Metadata launcher](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/launch-20261224_124529_082.json). |
| Seed đầu kỳ có provenance và snapshot `before` | PASS | Lô Posted #1 ngày 24/12/2026. Tồn và ledger 20 chai/900.000 đ, AR 0, số dư và ledger quỹ 1.000.000 đ, chưa có hóa đơn của ca. [Snapshot before](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-before.json). |
| TST-06 snapshot `draft` | PASS | Chủ dự án lưu và mở lại nháp #1. Tổng 240.000 đ, payment nháp 180.000 đ. Tồn, AR, quỹ và counter giữ nguyên. Snapshot thu lại có rowversion sau khi sửa script. [Snapshot draft](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-draft.json). |
| TST-06 snapshot `posted` | PASS | `BH-2026-000001` và `PT-2026-000001`. Tổng 240.000 đ, thu 180.000 đ, AR 60.000 đ, vốn 180.000 đ, lãi gộp 60.000 đ, tồn 16 chai/720.000 đ. SQL kiểm payment, số dư, ledger, audit, DocumentCounters, IdempotencyRequests và rowversion. [Snapshot posted](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-posted.json). |
| TST-06 snapshot `lookup` | PASS | Chủ dự án xác nhận tìm, lọc, mở lại `BH-2026-000001` và chỉ đọc. Tất cả metric SQL bằng `posted`. [Snapshot lookup](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-lookup.json). |
| TST-06 snapshot `recovered` | PASS | Chủ dự án xác nhận Desktop gặp timeout đọc, Resume đúng API QA và mở lại `BH-2026-000001`. Probe HTTPS độc lập quan sát timeout rồi `Healthy`. Snapshot SQL chỉ đọc khớp `posted` và `lookup` đủ 48/48 metric. [Probe HTTPS](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-qa-readiness-recovery-20261224_140645_090.json), [snapshot recovered](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-tst06-QA09-FINAL-20261224124445-recovered.json). |
| UI-06 danh sách, tìm, lọc, chi tiết và Posted chỉ đọc | PASS theo xác nhận chủ dự án | Xác nhận trên chính phiên Desktop publish của TST-06. Các ca UI khác cần bằng chứng theo từng thao tác. |
| UI-06 lưu và mở lại nháp, thanh toán một phần, ghi sổ | PASS theo xác nhận chủ dự án và SQL | Nháp #1 mở lại và ghi sổ thành công. Các snapshot `draft`/`posted` xác minh số tiền và trạng thái. Chưa có ghi nhận riêng cho từng phím tắt. |
| Quy đổi, nhiều dòng, tồn khả dụng và khuyến mại | PASS phạm vi quan sát trên Desktop publish | Fixture phụ có ảnh nháp #1: một Thùng = 10 Chai, hai dòng Chai gồm dòng KM giá 0, tổng 13 chai cơ sở, tồn khả dụng 20 chai và tiền hàng 720.000 đ. [PNG](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-real-sale-20261224_143929_382-unit-conversion.png), [JSON](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-real-sale-20261224_143929_382-unit-conversion.json). |
| CK tiền và bán chịu | PASS trên Desktop publish và SQL | Fixture phụ: ảnh CK và draft ghi CK tiền 72.000 đ, tổng 648.000 đ, thu 0. SQL xác nhận đã ghi sổ, 13 chai, vốn 585.000 đ, lãi gộp 63.000 đ, tồn 7 chai/315.000 đ, một AR 648.000 đ và 0 phiếu thu. [Ảnh CK](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-real-sale-20261224_144214_875-discount.png), [Ảnh draft](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-real-sale-20261224_144508_104-draft.png), [SQL](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-credit-posted-20261224_145256_314.json). |
| Barcode Enter, tìm khách/hàng, cảnh báo thiếu tồn, CK % | PASS theo xác nhận chủ dự án | Chủ dự án xác nhận nhóm B hoạt động bình thường sau danh sách thao tác cụ thể. Ảnh độc lập xác minh quy đổi, tồn khả dụng và CK tiền; các phím và chế độ CK % theo xác nhận thao tác. |
| Khách lẻ, thu đủ, Tab/Shift+Tab, F2/F3, Ctrl+S/Ctrl+Enter | PASS theo xác nhận chủ dự án ở nhóm B | Ca bán chịu có chứng từ và SQL riêng. Chưa có chứng từ thu đủ riêng trong fixture phụ tại lần kiểm tra cuối. |
| Admin/Cashier/Warehouse và giá vốn | PASS Desktop publish và API HTTPS publish | Admin có Bán hàng. Ảnh Dashboard Cashier có Bán hàng, Warehouse không có. API trả HTTP 200 cho Admin/Cashier nhưng loại cả hai trường giá vốn khỏi phản hồi Cashier, Warehouse nhận 403 khi gọi danh sách bán. [Ảnh Warehouse](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-real-sale-20261226_124526_258-permission.png), [ảnh Cashier](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-real-sale-20261226_124643_750-permission.png), [probe HTTPS](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-roles-http-20261226_122914_054.json). |
| Resize, ảnh và số đo cửa sổ/monitor/working area/DPI | PASS phạm vi Posted trên màn hình hiện tại | Đã xem PNG `list`, `posted`, `recovered` và `resize`. Cửa sổ hóa đơn 1096×683 và 1920×1032. Monitor 1920×1080, vùng làm việc 1920×1032, DPI 96 đo bằng Win32. Bảng, tổng tiền, Tra cứu/Đóng hiện ở cả hai kích thước, Lưu nháp/Ghi sổ bị vô hiệu hóa. [PNG resize](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-real-sale-20261224_141737_520-resize.png), [JSON](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224124445196/t09-real-sale-20261224_141737_520-resize.json). PNG nghiệp vụ nháp/quy đổi/CK/quyền còn theo fixture phụ. |
| 422 ngày tương lai trên Desktop publish | PASS hành vi Desktop và hậu kiểm SQL | Chủ dự án xác nhận thông báo ngày tương lai. Nháp #2 ngày 25/12/2026 giữ trạng thái nháp, 0 payment, AR, stock movement, audit ghi sổ và idempotency ghi sổ. Mã HTTP 422 thuộc contract và bằng chứng SQL/API; lượt Desktop ghi nhận thông báo. [SQL](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-future-draft-20261224_145937_404.json). |
| 409 phiên bản cũ trên Desktop publish | PASS hành vi Desktop và hậu kiểm SQL | Hai cửa sổ cùng fixture phụ. Chủ dự án xác nhận lỗi xung đột ở phiên A sau khi B lưu và Tra cứu. Nháp #2 giữ marker B, rowversion `0x0000000000000811` và không audit ghi sổ. Mã HTTP 409 thuộc contract của ca lỗi. [SQL](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-stale-draft-20261224_150146_552.json). |
| 401 thu hồi phiên Desktop | PASS trên Desktop và API HTTPS publish | Chủ dự án xác nhận Cashier trở về Login sau thu hồi. Hai PID xác nhận Cashier ở Login, Admin còn cửa sổ chính. Probe cùng lượt: GET Cashier 200 → 401, refresh 401, Admin 200, access token Cashier còn hạn theo thời gian. [Probe HTTPS](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-cashier-revocation-http-20261226_124911_930.json), [cửa sổ Desktop](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-cashier-desktop-revocation-20261226_125002_799.json). |
| Mất phản hồi POST sau commit và replay cùng key | PASS trên Desktop publish + API HTTPS publish | Nháp phụ #3. Relay loopback bỏ phản hồi POST 200 sau commit. Chủ dự án xác nhận Desktop báo chưa xác định, Tra cứu thấy `BH-2026-000002` Posted chỉ đọc. Relay replay một lần qua API sau GET Posted, HTTP 200, cùng key/payload và phản hồi khớp. SQL `committed` và `replayed` bằng 28/28 metric. [JSONL](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-fault-20261226_123932_518.jsonl), [SQL committed](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-fault-draft-3-committed.json), [SQL replayed](artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438/t09-ui-extra-fault-draft-3-replayed.json). |

### Đối chiếu Final Closeout

Đối chiếu độc lập sáu JSON ban đầu đạt 12/12 nhóm assertion. TST-06 giao dịch chuẩn **PASS**, `posted`, `lookup` và `recovered` khớp đủ 48/48 metric. Bản nháp chính thức có rowversion hợp lệ, khác Posted. Bản nháp legacy được giữ cùng bằng chứng. Các ca TST-07/08/09/10/15/27/28 đạt trong phạm vi SQL/JWT/TestServer đã chạy. Regression Release SQL TCP/TLS **131/131 PASS, 0 FAIL/SKIP** và STA **15/15 PASS** được kế thừa sau đối chiếu phiên bản.

**Chốt 26/12/2026: T09 DONE, T10 READY.** UI-06 đã đạt trên Desktop publish và SQL thật. Ca lỗi sau commit tách Desktop Tra cứu và API replay qua relay QA. Tương thích màn hình đầy đủ, LAN và SCM giữ phạm vi của T05-B/T16. [Ma trận và bằng chứng](artifacts/test-results/t09-final-closeout-20261224.md).
## T10-A · Nghiệm thu backend trả hàng

Closeout **DONE** trên lượt Windows độc lập của chủ dự án. TRX xác nhận 10/10 T10 và 141/141 hồi quy. [Bằng chứng lượt closeout](artifacts/test-results/t10-a-closeout-20261226.md).

Lượt `20261226134307391` chạy Release qua ASP.NET Core TestServer, JWT thật và fixture SQL `SalesManagement_T04_T10_20261226134307391` qua TCP/TLS có xác thực chứng chỉ. Nhóm T10 đạt **10 PASS / 0 FAIL / 0 SKIP**. Hồi quy đạt **141 PASS / 0 FAIL / 0 SKIP**. [TRX T10](artifacts/test-results/t10-returns-20261226134307391.trx), [TRX hồi quy](artifacts/test-results/t10-regression-20261226134307391.trx), [log Release](artifacts/test-results/t10-release-20261226134307391.log), [guard TCP/TLS](artifacts/test-results/t10-tls-20261226134307391.log).

| Ca | Kết quả và đối chiếu |
|---|---|
| TST-11 | **PASS**. Trả 120.000 đ, AR giảm 60.000 đ, quỹ chi 60.000 đ, nhập lại 2 đơn vị với giá vốn lịch sử 90.000 đ. Tồn còn 18/810.000 đ, AR 0, quỹ 120.000 đ. View doanh thu và giá vốn kỳ trả ghi −120.000 đ và −90.000 đ. Chặn lượng quá gốc và quá phần còn lại. |
| TST-12 | **PASS**. Trả 100.000 đ theo giá mua gốc, AP giảm 50.000 đ, quỹ thu 50.000 đ. Tồn giảm 2/90.000 đ, còn 18/810.000 đ. Chênh lệch +10.000 đ tách khỏi doanh thu bán. AP 0, quỹ 600.000 đ. Chặn thiếu tồn và trả quá lượng. |
| TST-29 và đồng thời | **PASS**. Hai trả hàng cùng dòng gốc, bán và trả mua tranh tồn, chi hoàn và chi mua tranh quỹ. Mỗi cặp có một giao dịch thành công và một giao dịch bị chặn. Quỹ ở ca tranh chấp còn 300.000 đ. Ca thiếu quỹ riêng giữ nháp, AR, tồn và counter nguyên trạng. |
| Snapshot, CK, KM, phần dư | **PASS**. Trả nhiều lần và trả hết, quy đổi thùng ×3, hàng khuyến mại, đổi tên hàng, đơn vị ngừng hoạt động và giá hiện hành. Net 100 đ phân bổ 33/33/34 đ. Tổng chiết khấu 2 đ và vốn gốc đối chiếu được. |
| JWT, rowversion, bất biến | **PASS**. Admin, Cashier và Warehouse bằng JWT thật. Từ chối quyền chéo, thiếu quyền quỹ, nguồn nháp và dòng khác chứng từ. `userId` giả không đổi audit actor. Rowversion cũ bị từ chối, Posted và hóa đơn gốc giữ nguyên. Thiếu `CostRead` thì bỏ trường giá vốn/chênh lệch khi đọc, post và replay. |
| Atomic, idempotency và mất phản hồi | **PASS**. Inject lỗi ở CashMovements, AuditLogs và IdempotencyRequests. Stock/debt/cash, ledger, trạng thái, rowversion và counter rollback. Tra cứu thấy Posted sau khi chặn phản hồi thành công ở HTTP handler, replay cùng payload/key giữ nguyên chứng từ, phiếu và số dư. Payload khác bị 409. |
| UI-08 và hạ tầng T05-B | UI-08 **NOT RUN tại lượt backend lịch sử này**. Desktop UI-08 đã nghiệm thu trong T10-B ngày 28/12/2026. T05-B **BLOCKED**. |

Chi tiết fixture, số dư, lịch sử lượt lỗi và phạm vi bằng chứng ở [biên bản T10-A](artifacts/test-results/t10-a-acceptance-20261226.md).

## T10-B · Kết quả kỹ thuật UI-08

Nghiệm thu T10-B **DONE** ngày 28/12/2026. Đối chiếu 18/18 ca Desktop publish thuộc chín lượt, 90 snapshot SQL, 65 PNG có metadata, SHA256 và regression 164/164. Tiêu chí DPI 125%/150%, LAN hai PC, Windows Service/SCM và nghiệm thu hạ tầng thuộc T05-B **BLOCKED**. [Biên bản closeout](artifacts/test-results/t10-final-closeout-20261228.md)

| Hạng mục | Kết quả |
|---|---|
| WinForms STA với HTTP fixture | **22 PASS / 0 FAIL / 0 SKIP**. Bốn phương án kết toán, snapshot và lượng còn lại, lọc và phân trang, quyền quỹ và CostRead, thiếu tồn/quỹ, stale, 401/403/409/422, retry cùng dữ liệu và phím tắt/resize trong harness. [TRX](artifacts/test-results/t10-desktop-sta-20261226_140659_155.trx) |
| SQL Server QA qua TCP/TLS | **11 PASS / 0 FAIL / 0 SKIP**. Ca mới kiểm giá trị preview, quyền xem vốn, lọc ngày/trạng thái và đối chiếu preview không tạo phiếu hay cấp số. [TRX](artifacts/test-results/t10-returns-20261226140718604.trx) |
| Full regression | **164 PASS / 0 FAIL / 0 SKIP**. Release 0 lỗi, 0 cảnh báo. [TRX](artifacts/test-results/t10-regression-20261226140718604.trx), [log build](artifacts/test-results/t10-release-20261226140718604.log) |
| Publish Windows x64 và probe HTTPS | **PASS**. Bootstrap Admin QA 1/1. API publish trả Healthy ở live/ready qua HTTPS với trust Windows mặc định, hai danh sách trả hàng ẩn danh trả 401. SQL guard xác nhận fixture riêng và TCP mã hóa. [Bootstrap TRX](artifacts/test-results/t10-desktop-auth-SalesManagement_T04_T10_20261227114942682.trx), [probe JSON](artifacts/t10-desktop-qa/SalesManagement_T04_T10_20261227114942682/https-probe-20261227_114957_093.json) |
| Desktop publish tương tác, bốn ca chuẩn | **4 PASS / 0 FAIL** ngày 27/12/2026. Có 16 snapshot SQL và 12 ảnh, DPI 96. UIA ghi nhận tạo và mở lại nháp, xác nhận ghi sổ, rồi tra cứu Posted trên Desktop publish. [Evidence](artifacts/t10-desktop-e2e/20261227130555374/summary.md) |
| Desktop publish tương tác, tiêu chí mở rộng | **14 PASS** qua các lượt riêng. Báo cáo hiện hành tách thiếu tồn/quỹ, stale/preview và resize/tooltip thành từng ca. [Biên bản](scripts/T10-DESKTOP-QA.md#kết-quả-nghiệm-thu-mở-rộng) |

Runner tự động hỗ trợ Plan và Run theo nhóm ca. Smoke chuẩn bị dữ liệu qua API publish HTTPS trên fixture T10 mới đạt **4/4** snapshot SQL `before` và **38/38** HTTP status đúng kỳ vọng. Bằng chứng này xác nhận dữ liệu đầu vào. [Log HTTP](artifacts/t10-desktop-qa/SalesManagement_T04_T10_20261227120841292/seed-http.json).

| Ca Advanced trên Desktop publish | Kết quả ngày 28/12/2026 |
|---|---|
| Đơn vị lịch sử và trả nhiều lần | **PASS**. Tên, đơn vị Thùng và hệ số 10 lấy từ gốc. Hai phiếu trả 0,2 và 0,3 thùng, còn 8 rồi 5 chai, vốn lịch sử 90.000 đ và 135.000 đ. [Evidence](artifacts/t10-desktop-e2e/20261228041835629/summary.md) |
| Trả vượt | **PASS**. Desktop cảnh báo và API preview trả 409 với 6 chai khi còn 5. SQL trước/sau khớp. [Evidence](artifacts/t10-desktop-e2e/20261228041835629/summary.md) |
| Thiếu tồn và thiếu quỹ | **2 PASS**. Giữ đúng nháp và giữ nguyên SQL khi chặn. Sau bổ sung qua nghiệp vụ, từng nháp được xác nhận lại, ghi sổ một lần và tra cứu chỉ đọc. [Evidence](artifacts/t10-desktop-e2e/20261228041704346/summary.md) |
| Stale version và preview thay đổi | **2 PASS**. Hai tiến trình Desktop, xung đột bản cũ và tra cứu phiên bản mới. Khi số tiền thay đổi, xác nhận mới hiển thị giảm nợ 0 đ và hoàn 120.000 đ. Hủy xác nhận giữ nguyên SQL. [Evidence](artifacts/t10-desktop-e2e/20261228042806990/summary.md) |

Security trên Desktop publish đạt **4 PASS**. Các dẫn chứng bao gồm audit theo vai trò, hai lần bàn giao đúng ID nháp hoàn tiền cho Admin, loại trường vốn khỏi phản hồi HTTP và thu hồi phiên với access/refresh 401. [Evidence](artifacts/t10-desktop-e2e/20261228043430272/summary.md).

| Ca Recovery trên Desktop publish | Kết quả ngày 28/12/2026 |
|---|---|
| GET timeout | **PASS**. Relay trì hoãn đúng GET, ghi nhận Desktop hủy sau khoảng 8 giây. Desktop đọc lại đúng phiếu Posted, các snapshot SQL khớp. [Evidence](artifacts/t10-desktop-e2e/20261228044901686/summary.md) |
| Mất phản hồi sau commit và replay | **PASS**. Relay bỏ đúng phản hồi 200, Desktop báo chưa xác định và tra cứu đúng ID. Replay một lần sau GET Posted cho cùng kết quả, giữ nguyên toàn bộ metrics SQL. [Evidence](artifacts/t10-desktop-e2e/20261228044952565/summary.md) |
| Resize, bàn phím, xác nhận | **PASS**. 850×590 và 1250×780 ở DPI 96, Tab/Shift+Tab, F2, Ctrl+S, Ctrl+Enter, mặc định Không. SQL trước/sau hủy khớp. [Evidence](artifacts/t10-desktop-e2e/20261228044619421/summary.md) |
| Tooltip | **PASS**. Tooltip từ ô sản phẩm hiển thị đầy đủ tên và kho. PNG, DPI và snapshot trước/sau hover được lưu. [Evidence](artifacts/t10-desktop-e2e/20261228044813549/summary.md) |

## T11-A · Nghiệm thu backend ngày 28/12/2026

Lượt cuối `20261228114718574` kiểm hợp đồng API bằng ASP.NET Core TestServer với JWT và SQL Server QA thật. Fixture bộ riêng là `SalesManagement_T04_T11_20261228114718574`, fixture T11 trong hồi quy là `SalesManagement_T04_T11_20261228114736223`. Log xác nhận `net_transport = TCP` và `encrypt_option = TRUE` cho các kết nối QA. [Log SQL](artifacts/test-results/t11-tls-20261228114718574.log)

| Ca SQL | Kết quả | Tiêu chí |
|---|---|---|
| `PostsOpeningAndInvoiceDebtsWithoutChangingRevenueOrStock` | PASS | Thu AR, chi AP toàn bộ/một phần, nợ đầu kỳ và nợ hóa đơn có trả hàng, nhiều phân bổ, AR/AP độc lập, thu/chi khác, sổ và ledger khớp, tồn kho và doanh thu giữ nguyên. |
| `FiltersLedgersAndEnforcesCashierScope` | PASS | FIFO theo ngày và ID, phân bổ do người dùng xác nhận, bộ lọc sổ, phân quyền API trực tiếp và giới hạn Cashier ở nợ bán hợp lệ. |
| `RejectsInvalidAndStaleDraftsWithoutPosting` | PASS | Kiểm số tiền, phạm vi, phân bổ và rowversion. Nháp và yêu cầu không hợp lệ không tạo ledger hoặc cấp số. Phiếu Posted bất biến. |
| `Tst13ConcurrentReceiptsCannotOverallocate` | PASS | TST-13. Hai phiếu thu cạnh tranh cùng dư AR, chỉ một phiếu ghi sổ. |
| `Tst29ConcurrentExpensesCannotOverdraw` | PASS | TST-29. Hai phiếu chi cạnh tranh cùng quỹ, chỉ một phiếu ghi sổ. |
| `RollbackAndReplayPreserveAtomicState` | PASS | Inject lỗi tại các bước ghi, đối chiếu rollback phiếu, phân bổ, dư nợ, quỹ, ledger, audit, counter và idempotency. Retry hợp lệ, từ chối payload khác với cùng key. |
| `ConcurrentIdenticalPostUsesAuthenticatedActorAndWritesOnlyOnce` | PASS | Hai post đồng thời cùng key và payload nhận cùng kết quả, chỉ một tác động nghiệp vụ. Audit lấy actor từ JWT. |

Release **0 cảnh báo, 0 lỗi**. T11-A **7/7 PASS**, hồi quy **171/171 PASS**, cả hai **0 FAIL, 0 SKIP**. T11-A **DONE**. Nghiệm thu Desktop UI và Desktop publish E2E thuộc T11-B/C. [Log Release](artifacts/test-results/t11-release-20261228114718574.log), [TRX T11-A](artifacts/test-results/t11-payments-20261228114718574.trx), [TRX hồi quy](artifacts/test-results/t11-regression-20261228114718574.trx)

## T11-B · Kiểm thử Desktop ngày 28/12/2026

Điều kiện SQL trước triển khai đạt **13/13 PASS**, 0 fail và 0 skip trên fixture `SalesManagement_T04_T11_20261228120204139`. Sáu ca bổ sung kiểm tranh chấp thu AR với trả bán, chi AP với trả mua, chi độc lập với mua hàng và chi hoàn, hai key trên một nháp, cùng luồng mất phản hồi sau commit rồi GET và replay. [TRX SQL](artifacts/test-results/t11-payments-20261228120204139.trx), [log TCP/TLS](artifacts/test-results/t11-tls-20261228120204139.log)

Bộ WinForms STA dùng HTTP fixture để kiểm UI và hợp đồng trao đổi. Ma trận chạy tương tác Desktop qua API publish HTTPS và SQL QA thuộc T11-C. [Ma trận T11-C](scripts/T11-DESKTOP-QA.md)

| Phạm vi | Kết quả lượt `20261228121806159` |
|---|---|
| Build Release | **0 cảnh báo, 0 lỗi**. [Log](artifacts/test-results/t11-release-20261228121806159.log) |
| STA với HTTP fixture | **26/26 PASS**. Bốn loại phiếu, lưu và mở lại nháp, phân bổ/FIFO, sổ và quyền, xung đột, phục hồi, phím tắt, resize và tooltip. [TRX](artifacts/test-results/t11-desktop-sta-20261228121806159.trx) |
| SQL QA TCP/TLS | **13/13 PASS**. [TRX](artifacts/test-results/t11-payments-20261228121806159.trx), [log SQL](artifacts/test-results/t11-tls-20261228121806159.log) |
| Hồi quy SQL QA | **203/203 PASS**. [TRX](artifacts/test-results/t11-regression-20261228121806159.trx) |
| Publish Windows x64 | **PASS** cho API và Desktop. Đối chiếu SHA256 bốn tệp EXE/DLL. [Manifest](artifacts/publish/t11/20261228121907680/sha256.json), [log API](artifacts/test-results/t11-desktop-publish-api-20261228121907680.log), [log Desktop](artifacts/test-results/t11-desktop-publish-desktop-20261228121907680.log) |

Cả ba bộ test có 0 fail và 0 skip. T11-B **DONE**. Desktop E2E trên gói publish vẫn **NOT RUN** trong ma trận T11-C.
