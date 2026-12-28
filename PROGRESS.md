# Tiến độ T11-A

## Khôi phục phiên

- Đã xác minh checkpoint trước khi sửa chứa 90 file được đối chiếu SHA256. [Checkpoint](artifacts/checkpoints/t11-a-before-20261228051312952/)
- Đã có contract thu chi và khung kiểm quyền. Các phần API ghi, API đọc, bộ test SQL và runner còn dang dở khi phiên trước dừng. Chưa có bằng chứng chạy T11-A ở checkpoint này.
- Giữ schema và ma trận quyền. Cashier chỉ thu AR từ nợ bán hàng, Admin xử lý các khoản còn lại theo quyền hiện có. Báo cáo công nợ và quỹ lần lượt dùng `DebtReadAll` và `CashReport`.
- File đã có từ phiên trước gồm `PaymentContracts.cs`, `PaymentAccess.cs` và cập nhật phân kỳ tại `TASKS.md`.

## Phần triển khai đã hoàn tất

- Đã nối controller, xử lý nháp và ghi sổ, tra cứu khoản nợ, FIFO và các API đọc sổ. File mới nằm trong `SalesManagement.Api/Payments`, contract tại `SalesManagement.Contracts/Payments` và đăng ký DI tại `SalesManagement.Api/Program.cs`.
- Đã thêm `scripts/verify-t11-local.ps1` và mở rộng guard bootstrap fixture để nhận riêng tên T11 timestamp. Build riêng API Release đạt 0 lỗi, 0 cảnh báo. Chưa dùng kết quả đó để đánh dấu SQL hoặc regression đạt.
- Bộ `PaymentSqlAcceptanceTests` có bảy ca nghiệm thu. Chạy `.\scripts\verify-t11-local.ps1` để build Release, kiểm bộ SQL riêng rồi hồi quy. Dùng `-SqlOnly` để chạy riêng bộ mới.

## Lượt kiểm thử đầu tiên

- Lượt build ban đầu báo 12 lỗi CS8752 trong cách gọi constructor ở test. Sau khi sửa, Release đạt 0 lỗi, 0 cảnh báo. [Log Release](artifacts/test-results/t11-release-20261228114539573.log)
- T11 SQL **6/6 PASS**, regression **170/170 PASS**, SQL QA `TCP / TRUE`. [SQL T11](artifacts/test-results/t11-payments-20261228114539573.trx), [regression](artifacts/test-results/t11-regression-20261228114539573.trx), [log TLS](artifacts/test-results/t11-tls-20261228114539573.log)
- Sau lượt này, dùng chung điều kiện nợ phát sinh từ hóa đơn bán Posted cho API đọc và ghi. Bổ sung ca đồng thời cùng key và actor giả trong payload.

## Trạng thái bàn giao ngày 28/12/2026

- Lượt `20261228114718574` xác nhận Release 0 cảnh báo, 0 lỗi, T11-A **7/7 PASS** và hồi quy **171/171 PASS**, 0 fail và 0 skip. Hai fixture T11 tách riêng cho bộ nghiệm thu và hồi quy. Kết nối SQL QA xác nhận `TCP / TRUE`. [Log Release](artifacts/test-results/t11-release-20261228114718574.log), [TRX T11-A](artifacts/test-results/t11-payments-20261228114718574.trx), [TRX hồi quy](artifacts/test-results/t11-regression-20261228114718574.trx), [log SQL](artifacts/test-results/t11-tls-20261228114718574.log)
- T11-A **DONE**, chờ chủ dự án thẩm định trước khi bắt đầu T11-B. T11-B, T11-C và T12 **TODO**. T05-B **BLOCKED**. [Ma trận nghiệm thu](TEST_PLAN.md#t11-a--nghiệm-thu-backend-ngày-28122026)

## T11-B · Khởi động ngày 28/12/2026

### Khôi phục phiên T11-B

- **DONE** cho bước kiểm SQL bổ sung. Đã đọc TRX 13/13 và log TCP/TLS của lượt `20261228120204139`. Bộ Desktop thực tế đã có editor/phân bổ, danh sách, sổ, recovery, tích hợp MainForm/Login và `WinFormsT11Tests.cs`.
- **IN PROGRESS** cho nghiệm thu T11-B. Chưa thấy TRX STA T11, hồi quy sau thay đổi Desktop hoặc thư mục publish T11. Kiểm tra tiến trình không thấy dotnet, sqlcmd, API hay Desktop còn chạy. Lệnh tiếp theo `./scripts/verify-t11-local.ps1 -DesktopOnly`, sau đó sửa lỗi nếu có trước khi chạy hồi quy và publish.
- Lượt STA đầu dừng ở build Release với 20 lỗi và 9 cảnh báo. Thiếu phần xử lý editor và phần hiển thị/tra cứu nguồn sổ, cùng lỗi kiểu tham số ở validation. STA chưa chạy. Đang hoàn thành các phần thiếu. [Log build](artifacts/test-results/t11-release-20261228121256965.log)
- Đã lưu bản sao các file Desktop và STA ở điểm khôi phục, cập nhật README, TASKS, TEST_PLAN và ngưỡng 25 ca STA trong runner. [Checkpoint](artifacts/checkpoints/t11-b-resume-20261228121415701/)
- Đã nối phần lưu, ghi sổ, tra cứu và retry trong `PaymentEditorOperations.cs`, hiển thị và tra cứu nguồn trong `PaymentLedgerDisplay.cs`. Đã sửa fixture STA để thao tác đúng kiểu bộ lọc ID và kiểm movement trả bán trước khi lọc phiếu thu khác. Bắt đầu xác minh Release và 25 ca STA bằng `./scripts/verify-t11-local.ps1 -DesktopOnly`.
- Desktop đã biên dịch. Lượt thứ hai dừng tại dự án test do thiếu namespace cho `SessionExpiredException` và bốn cảnh báo nullable trong `WinFormsT11Tests.cs`. STA vẫn chưa chạy. [Log build](artifacts/test-results/t11-release-20261228121526652.log)
- Lượt `20261228121601730` build sạch, STA 3 PASS và 22 FAIL. Phát hiện hai lỗi khởi tạo ComboBox trước khi mở editor và danh sách, cùng một ca sổ nợ quá thời gian. Đã sửa thứ tự cấu hình autocomplete và khởi tạo danh sách lựa chọn. [TRX lỗi](artifacts/test-results/t11-desktop-sta-20261228121601730.trx)
- Lượt `20261228121713088` build sạch, STA **25/26 PASS**. Ca còn lỗi kiểm nút Lưu có thể nhận focus ngay sau khi lưu thành công, lúc nút được tắt vì không có thay đổi. Kiểm lại khả năng nhận focus sau khi sửa nháp ở kích thước nhỏ nhất, rồi chạy bộ nghiệm thu đầy đủ và publish. [TRX](artifacts/test-results/t11-desktop-sta-20261228121713088.trx)
- Lượt nghiệm thu `20261228121806159` đạt Release 0 lỗi, 0 cảnh báo, SQL **13/13** và STA **26/26**. Đang chạy hồi quy trên fixture SQL TCP/TLS. Publish Windows x64 sẽ chạy sau khi hồi quy đạt. [Checkpoint](artifacts/checkpoints/t11-b-acceptance-20261228121806159/), [TRX STA](artifacts/test-results/t11-desktop-sta-20261228121806159.trx), [TRX SQL](artifacts/test-results/t11-payments-20261228121806159.trx)
- **T11-B DONE.** Hồi quy **203/203 PASS**. Đã đối chiếu lại các TRX với 0 fail và 0 skip, tám phiên SQL QA `TCP / TRUE` và bốn SHA256 của gói Windows x64. Đã cập nhật `README.md`, `TASKS.md`, `TEST_PLAN.md` và `ARCHITECTURE.md`. T11 **IN PROGRESS**, T11-C và T12 **TODO**, T05-B **BLOCKED**. Bàn giao gói publish và ma trận T11-C để chủ dự án thẩm định. [Hồi quy](artifacts/test-results/t11-regression-20261228121806159.trx), [SHA256](artifacts/publish/t11/20261228121907680/sha256.json), [ma trận T11-C](scripts/T11-DESKTOP-QA.md)

- Chủ dự án đã duyệt có điều kiện. T11 và T11-B **IN PROGRESS**, T11-C và T12 **TODO**, T05-B **BLOCKED**. Đã lưu 102 file và đối chiếu SHA256 trước khi sửa. [Checkpoint](artifacts/checkpoints/t11-b-before-20261228115904248/)
- Đã đối chiếu TRX T11-A 7/7, hồi quy 171/171, Release 0 cảnh báo và 0 lỗi, SQL `TCP / TRUE` từ lượt `20261228114718574`. Đang kiểm năm tình huống backend bổ sung trước khi triển khai Desktop. `TASKS.md` và `PROGRESS.md` đã cập nhật trạng thái. Bước tiếp theo là chạy SQL QA cho các tình huống thiếu rồi nối UI-09/10/11.
- Đã chuẩn bị ma trận T11-C với trạng thái **NOT RUN** và script publish Windows x64 vào thư mục theo timestamp, lưu SHA256 cho hai cặp API/Desktop EXE và DLL. Runner T11 có `-DesktopOnly` để chạy STA độc lập. [Ma trận](scripts/T11-DESKTOP-QA.md), [script publish](scripts/publish-t11-desktop-qa.ps1), [runner](scripts/verify-t11-local.ps1)
- Đối chiếu assertion cho thấy bộ T11-A cũ kiểm hai nháp cạnh tranh, post trùng key và replay sau phản hồi thành công. Cần thêm ca cạnh tranh AR với trả bán, AP với trả mua, quỹ với mua và hoàn tiền, hai key cho một nháp, và mất phản hồi sau commit rồi GET/replay. Kiểm thử các ca này đang thực hiện. [Bộ test SQL](SalesManagement.Tests/Integration/Database/PaymentSqlAcceptanceTests.cs)
- Gate trước Desktop PASS. Sáu ca mới trong `PaymentSqlAcceptanceTests.cs` và `PaymentSqlFixture.cs` phủ đủ năm tình huống, gồm hai đối thủ tranh quỹ. Lượt `20261228120204139` đạt **13/13 PASS**, 0 fail, 0 skip, Release 0/0 trên fixture QA TCP/TLS. Bước tiếp theo là triển khai danh sách/editor, sổ và STA. [TRX](artifacts/test-results/t11-payments-20261228120204139.trx), [log TLS](artifacts/test-results/t11-tls-20261228120204139.log), [log Release](artifacts/test-results/t11-release-20261228120204139.log)
