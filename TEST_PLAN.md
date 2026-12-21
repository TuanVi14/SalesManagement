# Kế hoạch kiểm thử và nghiệm thu

SM-QA | v0.1.0 | Kết quả nền tảng T04 cập nhật ngày 20/12/2026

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
