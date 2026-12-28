# T10-B · Nghiệm thu WinForms UI-08 trên Windows

Đóng nghiệm thu ngày 28/12/2026 · T10-B **DONE**

## Chạy bộ tự động

```powershell
.\scripts\verify-t10-desktop-e2e.ps1 -Plan
.\scripts\verify-t10-desktop-e2e.ps1 -Run -Scenario SaleDebt
.\scripts\verify-t10-desktop-e2e.ps1 -Run
.\scripts\verify-t10-desktop-e2e.ps1 -Plan -Group Advanced
.\scripts\verify-t10-desktop-e2e.ps1 -Run -Group Advanced
.\scripts\verify-t10-desktop-e2e.ps1 -Run -Group Advanced -Scenario ExcessQuantity
```

Mặc định là Plan. Run dùng phiên Desktop Windows tương tác và hỏi mật khẩu QA một lần. Có thể truyền `-AdminPassword (Read-Host 'Mật khẩu QA' -AsSecureString)` hoặc chọn `-Database` là fixture T10 đã có TRX bootstrap phù hợp. `-KeepDesktopOpen` giữ phiên QA tới khi đóng Desktop. Launcher xác minh SQL TCP/TLS, PID và HTTPS theo trust hiện có. Runner dùng API publish để tạo dữ liệu mẫu, UI Automation để thao tác trả hàng và SQL chỉ đọc để đối chiếu.

Bằng chứng theo lượt nằm trong `artifacts/t10-desktop-e2e`. Exit 1 báo lỗi, còn exit 2 báo ca bắt buộc chưa chạy. Xem `summary.md` và `owner-checklist.md` của lượt chạy để biết thao tác còn lại. Giữ nguyên chứng cứ của lượt dừng sau khi lưu hoặc ghi sổ chưa rõ kết quả.

Để kiểm lại lỗi mở editor UI-08, chạy riêng `SaleDebt` với fixture mới mặc định. Đối chiếu hàng `SaleDebt` trong `summary.md` và đủ bốn snapshot `before`, `draft`, `posted`, `lookup` trước khi chạy lệnh cho cả bốn ca chuẩn. Lượt chạy riêng vẫn trả exit 2 khi các hàng ngoài phạm vi có trạng thái `NOT RUN`.

Khi UI Automation dừng, xem `uia-steps.log` và `uia-failure.json` trong thư mục của ca. Lỗi trước đăng nhập được ghi ở thư mục gốc của lượt chạy. Chẩn đoán ghi bước cuối, thời gian chờ, PID và executable đã xác minh, handle và quan hệ owner của cửa sổ, cùng cây UIA của tiến trình QA. Ảnh chẩn đoán chỉ được lưu khi đã đăng nhập và cửa sổ QA đáp ứng điều kiện chụp an toàn.

`-Group` nhận `Standard`, `Advanced`, `Security`, `Recovery`, hoặc `All`. Mặc định giữ bộ bốn ca `Standard`. `-Scenario` vẫn chọn trực tiếp một hoặc nhiều ca, hoặc lọc các ca trong nhóm đã chỉ định. Các tên `InsufficientStockAndCash`, `StaleVersionAndPreviewChange` và `ResizeKeyboardConfirmationTooltip` chọn hai ca thành phần để mỗi tiêu chí có trạng thái riêng. Các ca mở rộng yêu cầu fixture mới. Xem `summary.json` để phân biệt ca đạt, ca lỗi và ca nằm ngoài phạm vi đã chọn.

## Kết quả nghiệm thu mở rộng

Các lượt dưới đây dùng cùng SHA256 của bốn binary API và Desktop. Mỗi lệnh chọn ca tạo fixture mới. Kết quả PASS của lượt trước vẫn có giá trị với bản publish tương ứng.

Tổng cộng **18 PASS**, **90 snapshot SQL**, **65 PNG có metadata**. Evidence vật lý ở DPI 96. DPI 125%/150%, LAN hai PC, Windows Service/SCM và nghiệm thu hạ tầng thuộc T05-B **BLOCKED**. [Biên bản closeout và ma trận 18 ca](../artifacts/test-results/t10-final-closeout-20261228.md)

| Phạm vi | Kết quả |
|---|---|
| Standard | 4/4, 16 snapshot và 12 ảnh. [Evidence](../artifacts/t10-desktop-e2e/20261227130555374/summary.md) |
| Advanced | 6/6. [Đơn vị và lượng vượt](../artifacts/t10-desktop-e2e/20261228041835629/summary.md), [thiếu tồn/quỹ](../artifacts/t10-desktop-e2e/20261228041704346/summary.md), [stale và preview](../artifacts/t10-desktop-e2e/20261228042806990/summary.md) |
| Security | 4/4. [Evidence](../artifacts/t10-desktop-e2e/20261228043430272/summary.md) |
| GET timeout | PASS. Một GET chi tiết bị hủy sau khoảng 8 giây. Tra cứu lại đúng phiếu Posted qua HTTPS với snapshot nguyên trạng. [Evidence](../artifacts/t10-desktop-e2e/20261228044901686/summary.md) |
| Mất phản hồi POST và replay | PASS. Relay ghi nhận upstream trả 200 rồi bỏ phản hồi. Desktop báo chưa xác định, tra cứu chính ID thành Posted chỉ đọc. Relay replay một lần sau GET Posted, trả 200 với cùng kết quả. SQL ở `committed`, `recovered` và `lookup` khớp. [Evidence](../artifacts/t10-desktop-e2e/20261228044952565/summary.md) |
| Resize và bàn phím | PASS ở 850×590 và 1250×780, DPI 96. Ctrl+Enter mở đúng hộp xác nhận mặc định Không. SQL trước/sau hủy khớp. [Evidence](../artifacts/t10-desktop-e2e/20261228044619421/summary.md) |
| Tooltip | PASS. UIA đọc đủ tên hàng và kho từ tooltip của đúng Desktop QA. Có PNG, DPI và snapshot trước/sau hover. [Evidence](../artifacts/t10-desktop-e2e/20261228044813549/summary.md) |

### Chạy lại Recovery trên Windows

```powershell
.\scripts\verify-t10-desktop-e2e.ps1 -Run -Group Recovery
```

Để kiểm riêng, thêm `-Scenario GetTimeoutRecovery`, `-Scenario PostResponseLossAfterCommitAndReplay`, `-Scenario ResizeKeyboardConfirmation` hoặc `-Scenario Tooltip`. Mỗi lần chạy riêng có fixture mới. Không mở ứng dụng khác lên trước cửa sổ QA hoặc di chuyển chuột trong bước kiểm bàn phím và tooltip.

Runner build relay QA từ `scripts/t10-qa-relay` cho hai ca lỗi mạng và xác minh cổng loopback thuộc đúng PID. Relay đối chiếu manifest, SHA256 của API và đúng ID, nguồn, mã QA. HTTPS dùng chứng chỉ localhost và trust Windows hiện có. GET chỉ trì hoãn một yêu cầu tra cứu đã bật mô phỏng. POST chỉ bỏ phản hồi thành công của đúng phiếu và chỉ replay sau khi Desktop nhận GET Posted. Không có thao tác dừng API để tạo timeout. Kết quả nằm trong `relay.jsonl`, `relay-process.json`, `relay-hashes.json` cùng SQL và ảnh của ca. Nếu lượt dừng sau POST, dùng snapshot và SQL chỉ đọc để xác định trạng thái trước khi thao tác lại.

Chạy PowerShell 7.4 trở lên trong phiên Desktop tương tác trên Windows x64 có .NET 10, SQLCMD và quyền tạo fixture QA trên `TUAN-VI\MSI`. Dùng chứng chỉ SQL hiện được Windows tin cậy và chứng chỉ localhost có private key. Giữ cấu hình TLS, firewall, SCM và độ phân giải đang dùng. Sử dụng dữ liệu giả lập.

## Publish, tạo fixture và chạy HTTPS loopback

Chạy từ gốc repo. Tạo tên fixture riêng cho mỗi lượt; tuyệt đối không điền tên database nghiệp vụ.

```powershell
.\scripts\publish-t10-desktop-qa.ps1
$db = 'SalesManagement_T04_T10_' + [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
.\scripts\new-t09-desktop-fixture.ps1 -Database $db -QaSuite T10
Write-Host "Database=$db"
.\scripts\start-t09-desktop-local.ps1 -Database $db -QaSuite T10
```

Hai script dùng chung giữ chế độ T09 mặc định. Tham số `-QaSuite T10` chọn đúng prefix fixture, bản publish và thư mục chứng cứ T10. Tài khoản là `t04-fixture-admin` cùng mật khẩu QA đã nhập qua prompt bảo mật. Launcher kiểm TRX bootstrap, tên instance/database, schema, tài khoản sẵn sàng, SQL TCP/TLS, sức khỏe API qua HTTPS với trust mặc định và PID sở hữu cổng loopback. Chọn `-ProbeOnly` để chạy hai health check và xác nhận hai endpoint danh sách trả hàng từ chối phiên ẩn danh với HTTP 401. Chế độ này dừng API sau khi lưu kết quả. Lượt nghiệm thu vật lý dùng lệnh không có switch này. Đóng Desktop sẽ dừng tiến trình API QA của lượt chạy.

## Tạo bốn ca chuẩn qua Desktop

Trong cửa sổ PowerShell thứ hai ở gốc repo, điền lại đúng biến `$db`. Tạo mã riêng cho mỗi ca. Giữ bốn đối tượng kho, hàng, đối tác và quỹ độc lập giữa các ca để bút toán không lẫn nhau.

```powershell
$scenario = 'SaleDebt'   # Hoặc SaleRefund, PurchaseDebt, PurchaseRefund
$tag = if ($scenario -eq 'PurchaseRefund') { 'BUYREFUND' } else { $scenario.ToUpperInvariant() }
$qa = "QA10-$tag-$([datetime]::UtcNow.ToString('yyyyMMddHHmmss'))"
Write-Host "Case=$qa Scenario=$scenario"
```

Trong các danh mục, tạo hàng đơn vị cơ sở Chai, kho, khách hàng hoặc nhà cung cấp phù hợp với ca, và một quỹ Tiền mặt. Cả bốn đối tượng dùng đúng mã `$qa`; tên tiếng Việt dài của hàng giúp thử tooltip. Ghi lô số dư đầu kỳ bằng Desktop, một dòng tồn và một dòng quỹ 1.000.000 đ. Dùng cùng ngày nghiệp vụ cho lô và hai chứng từ. Đặt ghi chú của hóa đơn gốc và của phiếu trả đúng bằng `$qa`. Ca chuẩn có một dòng, không chiết khấu, trả hai chai. Ghi sổ hóa đơn gốc bằng màn hình Bán hàng hoặc Mua hàng trước khi chụp `before`.

| Ca | Tồn mở đầu | Hóa đơn gốc và tiền tại chỗ | Dự kiến trên nháp trả và kết quả |
|---|---|---|---|
| SaleDebt | 20 chai / 900.000 đ | Bán 4 × 60.000 đ, thu 0 đ | Trả 120.000 đ, giảm AR 120.000 đ, không quỹ. AR còn 120.000 đ. Tồn 18 / 810.000 đ, quỹ 1.000.000 đ. |
| SaleRefund | 20 chai / 900.000 đ | Bán 4 × 60.000 đ, thu 180.000 đ vào quỹ ca | Trả 120.000 đ, giảm AR 60.000 đ, chi hoàn 60.000 đ. AR còn 0. Tồn 18 / 810.000 đ, quỹ 1.120.000 đ. |
| PurchaseDebt | 10 chai / 400.000 đ | Mua 10 × 50.000 đ, trả 0 đ | Trả 100.000 đ, giảm AP 100.000 đ, không quỹ. AP còn 400.000 đ. Tồn 18 / 810.000 đ, quỹ 1.000.000 đ. |
| PurchaseRefund | 10 chai / 400.000 đ | Mua 10 × 50.000 đ, trả 450.000 đ từ quỹ ca | Trả 100.000 đ, giảm AP 50.000 đ, nhận hoàn 50.000 đ. AP còn 0. Tồn 18 / 810.000 đ, quỹ 600.000 đ. |

Các ca trả bán nhập lại vốn lịch sử 90.000 đ và có `TBH`. Chi hoàn phát sinh phiếu `PC`. Các ca trả mua xuất giá vốn bình quân 90.000 đ và có `TMH`. Chênh lệch +10.000 đ chỉ hiện khi có quyền xem vốn; nhận hoàn phát sinh phiếu `PT`.

1. Chụp `before` ngay sau khi post gốc. Vào **Trả hàng bán** hoặc **Trả hàng mua**, lập nháp. Tìm đúng gốc Posted theo số chứng từ, chọn dòng gốc và kiểm đơn vị snapshot, lượng gốc, đã trả và còn trả. Nhập 2, bấm **Xem trước** và đối chiếu ba giá trị công nợ gốc, giảm nợ và tiền thực tế.
2. Lưu, đóng, tìm lại theo trạng thái Nháp và ngày, mở lại rồi chụp `draft`. Xác minh thời điểm trước ghi sổ có thể sửa nháp. Sau khi chụp, tránh lưu lại nháp trong ca chuẩn; nếu cần sửa, dùng ca độc lập.
3. Với Refund, chọn quỹ theo đúng mã ca. So sánh số hiện trong xác nhận với bảng. Xác nhận đúng một lần. Chụp `posted`. Ở chế độ Posted, lượng, ngày và ghi chú chỉ đọc, thao tác lưu và ghi sổ bị khóa.
4. Dùng bộ lọc trạng thái và ngày rồi mở lại đúng mã/ID Posted. Chụp `lookup`. Sau khi phục hồi tra cứu ở ca gián đoạn có kiểm soát, chụp thêm `recovered`; bước này đối chiếu với `lookup`.

```powershell
# Gọi từng dòng ở đúng thời điểm tương ứng.
.\scripts\verify-t10-desktop-transaction.ps1 -Database $db -CaseCode $qa -Scenario $scenario -Stage before
.\scripts\verify-t10-desktop-transaction.ps1 -Database $db -CaseCode $qa -Scenario $scenario -Stage draft
.\scripts\verify-t10-desktop-transaction.ps1 -Database $db -CaseCode $qa -Scenario $scenario -Stage posted
.\scripts\verify-t10-desktop-transaction.ps1 -Database $db -CaseCode $qa -Scenario $scenario -Stage lookup
.\scripts\verify-t10-desktop-transaction.ps1 -Database $db -CaseCode $qa -Scenario $scenario -Stage recovered
```

Snapshot chỉ đọc kiểm số dư và tổng ledger, liên kết gốc và rowversion, lượng/giá vốn, doanh thu trả bán, phiếu tiền và movement, actor, audit, idempotency và counter. Nó yêu cầu launch metadata và bootstrap TRX, xác minh lại SQL TCP/TLS và fixture. Bước lookup/recovered yêu cầu toàn bộ metrics giữ nguyên. Không chạy nghiệp vụ khác trong khi chụp chuỗi snapshot; counter thuộc cửa hàng QA. Với ca chỉ giảm nợ do Cashier hoặc Warehouse ghi sổ, thêm `-ActorLogin 'QA10-CASHIER'` hoặc tên QA tương ứng để kiểm actor. Nếu ca chuẩn lỗi, giữ snapshot lỗi, tạo mã ca mới để chạy lại.

## Ca riêng về rủi ro và quyền

| Ca | Thao tác và kết quả kỳ vọng |
|---|---|
| Snapshot lịch sử, trả từng phần | Tạo hàng có quy đổi Thùng ×10; gốc là một dòng nhập bằng Thùng. Sau khi ghi gốc, có thể đổi tên danh mục hoặc ngừng dùng đơn vị phụ thông qua API/UI QA nếu hợp lệ. Khi trả, grid giữ tên/đơn vị snapshot và hệ số gốc. Trả hai lần bằng lượng nhập hợp lệ chẳng hạn 0,2 rồi 0,3 thùng; sau lần đầu còn 8 chai và sau lần hai còn 5 chai. Thử lượng quy đổi 6 chai khi còn 5 để thấy server từ chối. |
| Cashier và Warehouse | Tạo tài khoản QA `QA10-CASHIER` và `QA10-WAREHOUSE` với vai trò mặc định, hoàn tất đổi mật khẩu bắt buộc. Cashier mở Trả hàng bán và ghi sổ SaleDebt. Warehouse mở Trả hàng mua và ghi sổ PurchaseDebt. Phiên thiếu `CostRead` không thấy vốn hoặc chênh lệch. Mỗi vai trò không mở được loại trả của vai trò kia. |
| Thiếu quyền hoàn tiền | Ca Refund tương ứng. Mở bằng tài khoản có quyền trả nhưng thiếu quyền thu/chi, lưu nháp, thấy hướng dẫn chuyển người có quyền. Chụp SQL `blocked` sau `draft` để kiểm không phát sinh bút toán. Admin ghi sổ đúng nháp; giữ cùng ID để đối chiếu `posted`. |
| Thiếu tồn và thiếu quỹ | Dùng ca riêng. Với trả mua, bán bớt hàng QA để tồn hiện tại nhỏ hơn lượng định trả; tồn và chứng từ trả giữ nguyên khi server từ chối. Với trả bán, thử chọn quỹ QA chưa có số dư thay quỹ chuẩn, nhận thông báo thiếu quỹ, giữ nháp. Kiểm lại sau khi chọn đúng quỹ và xác nhận số tiền mới. |
| Rowversion và số tiền thay đổi | Hai phiên QA mở cùng nháp. Phiên B lưu trước, phiên A lưu hoặc ghi sổ trên phiên bản cũ, thấy yêu cầu tra cứu lại. Dùng gốc khác có nhiều nháp trả để lần trả thứ nhất thay đổi lượng còn trả hoặc số dư gốc; phiên mở nháp còn lại phải tải lại và xác nhận theo dữ liệu mới. |
| Phiên bị thu hồi | Dùng Cashier/Warehouse QA trong một phiên và Admin QA ở phiên riêng. Từ Admin vô hiệu hóa đúng tài khoản QA đang thao tác. Ở phiên bị thu hồi, dùng **Tìm** hoặc **Tra cứu** để kích hoạt API. Mong đợi yêu cầu đăng nhập lại và giữ nguyên bút toán trước đó. Khôi phục tài khoản QA bằng UI nếu cần. |
| Gián đoạn khi tra cứu | Với nháp/Posted QA đã biết ID, dùng Windows Resource Monitor chỉ tạm dừng đúng PID API loopback từ `launch-*.json` sau khi đối chiếu đường dẫn EXE. Trong lúc dừng, thử tra cứu, thấy thông báo timeout. Resume PID ngay, rồi tra cứu lại đúng ID. Ghi snapshot `recovered` sau khi tra được Posted. Không dừng SQL hay thay cấu hình mạng. |
| Mất phản hồi POST | Chỉ xác nhận ca vật lý khi môi trường QA có thể làm rơi đúng phản hồi POST, tách biệt lỗi đọc ở hàng trên. Khi UI báo chưa rõ, tra cứu đúng ID. Nếu Posted, mở chỉ đọc. Nếu vẫn Nháp và đúng rowversion đã gửi, nút thử lại giữ key và payload. Nếu rowversion đổi, tải lại và xác nhận mới theo nháp hiện hành. Giữ snapshot và log QA đã lọc bí mật; chưa có mô phỏng vật lý thì ghi NOT RUN. |
| Resize và bàn phím | Thử cửa sổ nhỏ/lớn, Tab/Shift+Tab, F2 tìm gốc, Ctrl+S lưu, Ctrl+Enter mở xác nhận và Cancel, thao tác lượng trong grid và tooltip tên hàng. Nút thao tác và thông báo có thể tiếp cận ở kích thước làm việc đã ghi. Môi trường tham chiếu 1366×768; ghi NOT RUN cho DPI hoặc màn hình vật lý chưa kiểm. |

Các ca quy đổi, nhiều lần, thiếu tồn và stale dùng chứng cứ riêng; bộ snapshot chuẩn yêu cầu đúng một gốc và một phiếu trả với số liệu trong bảng.

## Ảnh, số đo DPI và bàn giao

Trong cửa sổ PowerShell thứ hai, chạy lệnh tương ứng rồi đưa cửa sổ QA về foreground trong thời gian đếm ngược. Chỉ chụp dữ liệu giả lập. Các stage `list` và `permission` yêu cầu cửa sổ chính, các stage còn lại yêu cầu đúng cửa sổ trả hàng theo `-ReturnKind`.

```powershell
.\scripts\save-t09-desktop-evidence.ps1 -Database $db -QaSuite T10 -ReturnKind sale -Stage draft
.\scripts\save-t09-desktop-evidence.ps1 -Database $db -QaSuite T10 -ReturnKind sale -Stage resize
# Đổi -ReturnKind purchase và -Stage theo màn hình thực tế.
```

Script chụp kiểm PID/EXE của launcher, lưu PNG và JSON gồm kích thước monitor, vùng làm việc, kích thước cửa sổ, DPI và tỷ lệ. Đính kèm `launch-*.json`, TRX bootstrap, các snapshot SQL, ảnh và kết quả từng ca vào biên bản. Tách kết quả Desktop publish qua HTTPS khỏi tests WinForms STA dùng HTTP fixture và SQL Server integration. Giữ nguyên dữ liệu/chứng cứ QA khi cần điều tra; thoát Desktop để dừng API của launcher. Không dùng lệnh xóa cơ sở dữ liệu để hoàn tác giao dịch.
