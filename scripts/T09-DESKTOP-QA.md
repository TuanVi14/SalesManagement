# T09 · Nghiệm thu UI-06 trên Windows

Chạy trực tiếp bằng PowerShell 7.4+ trên Windows có .NET 10 x64, SQLCMD, quyền tạo cơ sở dữ liệu QA trên `TUAN-VI\MSI`, chứng chỉ SQL được Windows tin cậy và chứng chỉ localhost có private key trong CurrentUser/My. Sử dụng phiên desktop tương tác. Giữ nguyên cấu hình TLS, firewall và độ phân giải đang dùng. Khởi tạo fixture riêng cho mỗi lượt nghiệm thu và giữ lại fixture cùng evidence khi thất bại.

## Khởi tạo fixture và phiên HTTPS

Chạy từ gốc repository.

```powershell
dotnet build SalesManagement.sln -c Release
dotnet publish SalesManagement.Api -c Release -r win-x64 --self-contained false -o artifacts/publish/t09/api
dotnet publish SalesManagement.Desktop -c Release -r win-x64 --self-contained false -o artifacts/publish/t09/desktop
$db = 'SalesManagement_T04_T09_' + [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
.\scripts\new-t09-desktop-fixture.ps1 -Database $db
$qa = 'QA09-FINAL-' + [datetime]::UtcNow.ToString('yyyyMMddHHmmss')
Write-Host "Database=$db Case=$qa"
.\scripts\start-t09-desktop-local.ps1 -Database $db
```

Các bước build, publish và tạo fixture phải thành công trước khi mở phiên. Script bootstrap chỉ chạy một ca xác thực thật để tạo tài khoản giả lập `t04-fixture-admin`. Nhập mật khẩu riêng của lượt QA qua prompt bảo mật. Launcher yêu cầu TRX bootstrap PASS, kiểm đúng instance, database, schema, tài khoản và phiên SQL TCP mã hóa trước khi chạy API. Nó cấu hình Kestrel loopback, xác minh HTTPS live/ready bằng trust Windows mặc định và đối chiếu tiến trình sở hữu cổng trước khi mở Desktop. Giữ cửa sổ PowerShell chạy launcher. Đóng Desktop sẽ dừng tiến trình API QA. Sao chép giá trị `$db` và `$qa` vào cửa sổ PowerShell khác để chụp bằng chứng khi Desktop đang chạy.

## Seed tất định qua UI

Đăng nhập admin QA. Tạo bốn đối tượng giả lập dùng chung mã `$qa` ở bốn danh mục độc lập.

| Đối tượng | Giá trị |
|---|---|
| Hàng | Tên tiếng Việt dài để thử tooltip, cơ sở Chai, đơn vị Thùng hệ số 10, barcode giả là 14 chữ số cuối của mã QA |
| Kho | Kho QA T09 |
| Khách | Khách QA T09, chọn loại khách hàng, số điện thoại giả `0000000000` |
| Quỹ | Quỹ QA T09, phương thức Tiền mặt |

Qua **Kho hàng → Số dư đầu kỳ**, lập và ghi sổ đúng một lô ngày kinh doanh hiện tại. Seed 20 chai trị giá 900.000 đ cho hàng/kho và 1.000.000 đ cho quỹ. Để công nợ ban đầu bằng 0. Giữ số lô và ảnh đối chiếu đầu kỳ trong biên bản. Chạy snapshot `before` ngay sau đó. Snapshot phải xác minh kho, giá trị kho, AR, quỹ và ledger khớp trước khi lập hóa đơn.

```powershell
.\scripts\verify-t09-desktop-transaction.ps1 -Database $db -CaseCode $qa -Stage before
```

## TST-06 và các snapshot

1. Vào **Bán hàng** và lập hóa đơn với ngày seed, khách và kho của ca. Dùng `$qa` làm ghi chú. Thử barcode Enter, typed dropdown, tooltip tên/hệ số, Tab/Shift+Tab, thu/phóng cửa sổ. Có thể thử nhiều dòng, khuyến mại và CK %/tiền trước khi lưu. Chốt đầu vào TST-06 đúng một dòng 4 Chai × 60.000 đ, CK 0, thanh toán 180.000 đ vào quỹ QA.
2. Lưu nháp và mở lại. Kiểm số liệu, trạng thái và các thao tác được phép. Chạy snapshot `draft`. Lưu lại bằng chứng màn hình trước khi post.
3. Xác nhận ghi sổ một lần. Kiểm Posted chỉ đọc, ghi nhận số BH/PT, chạy snapshot `posted`. Mong đợi doanh thu thuần 240.000 đ, vốn 180.000 đ, lãi gộp 60.000 đ, tồn 16 chai/720.000 đ, AR tăng 60.000 đ, quỹ tăng 180.000 đ. SQL đối chiếu payment, ledger, audit, rowversion, counter và kết quả idempotency liên kết đúng hóa đơn.
4. Tìm số chứng từ trong danh sách, mở và tra cứu lại bản Posted. Chạy snapshot `lookup` để xác minh không phát sinh ghi mới.
5. Diễn tập đọc mất kết nối chỉ khi có thể suspend/resume an toàn tiến trình API QA trong Windows Resource Monitor. Lấy PID và URL từ file `launch-*.json`; kiểm lại cổng loopback và đường dẫn tiến trình trỏ đúng `artifacts/publish/t09/api/SalesManagement.Api.exe`. Khi không có thao tác ghi đang chạy, suspend đúng PID QA, thử tra cứu GET và ghi nhận timeout, resume ngay rồi tra cứu lại. Chỉ sau khi đọc phục hồi thành công mới chụp `recovered`. Nếu không thực hiện được, ghi NOT RUN. Ca này kiểm tra phục hồi thao tác đọc. Để xác minh mất phản hồi sau commit và retry POST cùng key trên bản publish, dùng fixture mới và cơ chế tái hiện có kiểm soát, tra cứu trước mọi retry. Lượt kiểm thử HTTP fixture và SQL integration có bằng chứng riêng cho lỗi này.

```powershell
# Chạy từng lệnh ngay sau khi hoàn thành bước tương ứng ở trên.
.\scripts\verify-t09-desktop-transaction.ps1 -Database $db -CaseCode $qa -Stage draft
.\scripts\verify-t09-desktop-transaction.ps1 -Database $db -CaseCode $qa -Stage posted
.\scripts\verify-t09-desktop-transaction.ps1 -Database $db -CaseCode $qa -Stage lookup
.\scripts\verify-t09-desktop-transaction.ps1 -Database $db -CaseCode $qa -Stage recovered
```

Snapshot lỗi được giữ nguyên. Nếu cần làm lại, tạo fixture và mã ca mới. Dùng fixture khác cho ca bán lẻ, thiếu tồn, nhiều dòng, chiết khấu, quyền hoặc lỗi nhằm giữ TST-06 độc lập. Kiểm riêng Cashier không thấy giá vốn và Warehouse thiếu quyền ghi sổ. Ghi PASS/FAIL/NOT RUN từng ca theo TEST_PLAN.md.

## Bằng chứng ảnh vật lý và biên bản

Chạy lệnh ở cửa sổ PowerShell thứ hai rồi đưa cửa sổ Desktop vừa được launcher mở lên trước trong thời gian đếm ngược. Chọn stage thực tế trong `list`, `unit-conversion`, `discount`, `draft`, `posted`, `lookup`, `recovered`, `resize`, `permission`. Chỉ chụp dữ liệu giả lập, tránh màn hình đăng nhập.

```powershell
.\scripts\save-t09-desktop-evidence.ps1 -Database $db -Stage posted
```

Ghi kết quả và lỗi vào biên bản ca. Đính kèm PNG, JSON đo work area và DPI, metadata launch, TRX bootstrap, các snapshot và phiên bản build, cùng nhật ký kiểm thử tình huống lỗi đã che dữ liệu nhạy cảm. Phân biệt Windows Desktop publish HTTPS nối SQL thật, HTTP fixture WinForms STA và backend SQL integration. Tham chiếu kết quả T07-B đầu kỳ–mua–bán trong báo cáo backend riêng. Để chủ dự án thẩm định trước khi thay đổi trạng thái T09.

## Bổ sung bằng chứng T09-D sau closeout

### A. Timeout đọc và resize trên hóa đơn đã ghi sổ

Giữ fixture và chứng từ chuẩn hiện có. Nếu phiên đã đóng, mở lại bằng launcher ở cửa sổ PowerShell 7.4+ riêng. Lệnh dưới đây xác minh đúng fixture, EXE và chủ sở hữu cổng loopback trước khi người vận hành dùng Resource Monitor.

```powershell
$db = 'SalesManagement_T04_T09_20261224124445196'
$qa = 'QA09-FINAL-20261224124445'
$folder = "artifacts/t09-desktop-qa/$db"
$launchFile = Get-ChildItem -LiteralPath $folder -Filter 'launch-*.json' -File |
    Sort-Object Name -Descending | Select-Object -First 1
if (-not $launchFile) { throw 'Thiếu metadata launch QA.' }
$launch = Get-Content -LiteralPath $launchFile.FullName -Raw | ConvertFrom-Json
if ($launch.database -ne $db -or $launch.apiUrl -notmatch '^https://localhost:\d+$') {
    throw 'Metadata không thuộc fixture QA đã nghiệm thu.'
}
$api = Get-Process -Id $launch.apiPid -ErrorAction Stop
$port = ([uri]$launch.apiUrl).Port
$path = (Resolve-Path 'artifacts/publish/t09/api/SalesManagement.Api.exe').Path
$owner = @(Get-NetTCPConnection -LocalAddress '127.0.0.1' -LocalPort $port -State Listen)
if ($api.Path -ne $path -or $owner.Count -ne 1 -or $owner[0].OwningProcess -ne $api.Id) {
    throw 'PID hoặc listener QA không khớp.'
}
[pscustomobject]@{ Fixture = $db; Pid = $api.Id; Url = $launch.apiUrl; Executable = $api.Path }
```

1. Tìm `BH-2026-000001` và chuẩn bị thao tác tải lại danh sách bán hàng. Khi mọi thao tác ghi đã kết thúc, tạm dừng đúng PID vừa in trong Resource Monitor → CPU. Tải lại một lần và ghi thời điểm, câu báo lỗi Desktop. Mong đợi thao tác đọc báo máy chủ phản hồi quá chậm. Resume ngay đúng PID sau khi quan sát, kể cả khi câu báo lỗi khác kỳ vọng.
2. Sau Resume, tải lại danh sách, tìm và mở `BH-2026-000001`. Mong đợi bản Posted chỉ đọc. Chạy lệnh `recovered` sau khi đã mở thành công. Mong đợi **PASS** với cùng 48/48 metric của `lookup` và `posted`.
3. Giữ nguyên độ phân giải Windows. Chụp `list`, `posted`, `recovered` ở đúng trạng thái quan sát. Thu/phóng cửa sổ chi tiết sao cho vẫn nằm trong một monitor. Kiểm vùng cuộn, trường và nút cần thiết còn nhìn thấy hoặc tiếp cận được. Chụp `resize`; ghi kích thước ở ít nhất hai trạng thái. Đọc trực quan PNG, đối chiếu `windowBounds`, `screenBounds`, `workingArea` và `deviceDpi` từ JSON cùng tên.

```powershell
.\scripts\verify-t09-desktop-transaction.ps1 -Database $db -CaseCode $qa -Stage recovered
# Chạy riêng từng lệnh ở đúng trạng thái UI. Chuyển foreground trong 20 giây.
.\scripts\save-t09-desktop-evidence.ps1 -Database $db -Stage list -DelaySeconds 20
.\scripts\save-t09-desktop-evidence.ps1 -Database $db -Stage posted -DelaySeconds 20
.\scripts\save-t09-desktop-evidence.ps1 -Database $db -Stage recovered -DelaySeconds 20
.\scripts\save-t09-desktop-evidence.ps1 -Database $db -Stage resize -DelaySeconds 20
```

### B. Nhập liệu, bàn phím và thanh toán trên fixture phụ

Mở PowerShell 7.4+ riêng từ gốc repo. Tạo fixture mới để giữ ca chuẩn độc lập. Dùng mật khẩu QA chọn cục bộ qua prompt và ghi lại mã ca, không lưu mật khẩu vào biên bản.

```powershell
$stamp = [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
$db = "SalesManagement_T04_T09_$stamp"
$qa = 'QA09-UI-' + $stamp.Substring(0, 14)
Write-Host "Fixture $db | Ca $qa | Barcode $($stamp.Substring(0, 14))"
.\scripts\new-t09-desktop-fixture.ps1 -Database $db
.\scripts\start-t09-desktop-local.ps1 -Database $db
```

Tạo hàng Chai, Thùng ×10, barcode giả đã in, một khách QA, một kho và một quỹ tiền mặt. Gắn barcode vào Thùng nếu giao diện danh mục cho chọn đơn vị barcode. Ghi đầu kỳ 20 chai/900.000 đ và AR 0; ghi số lô vào biên bản. Chạy thứ tự sau và đánh dấu riêng từng kết quả.

| Thao tác | Kết quả mong đợi |
|---|---|
| F3, gõ mã khách + Enter. F2, gõ barcode + Enter. F2, tìm hàng theo tên/mã và thêm dòng bằng nút | Focus đúng trường. Chọn đúng khách/hàng QA. Barcode thêm đúng dòng, đúng đơn vị đã cấu hình. |
| Cùng hàng/kho, nhập 1 Thùng × 600000, 2 Chai × 60000 và 1 Chai KM. Kiểm Tab/Shift+Tab | Lượng cơ sở là 13 chai. Dòng KM có giá 0. Tổng trước CK 720.000 đ. Focus chuyển hai chiều và không bỏ sót ô bắt buộc. Chụp `unit-conversion`. |
| Tạm tăng dòng KM từ 1 lên 9, chọn **Cập nhật tồn/nợ**, rồi trả về 1 | Lượng gộp 21 vượt 20 chai khả dụng, giao diện tô/cảnh báo dòng thiếu. Khi trả về 13 chai, cảnh báo thiếu tồn hết sau khi cập nhật. |
| Đổi CK từ 10% sang 72000 đ | Cả hai chế độ cho tổng 648.000 đ. Chụp `discount`. |
| Chọn Khách lẻ, thử Thu 0. Sau đó nhập `648000` và chọn quỹ tiền mặt | Thu thiếu bị chặn, thu đủ hợp lệ, nợ mới 0. Lưu nháp bằng Ctrl+S và mở lại. |
| Lập nháp riêng cho khách QA, Thu 0, lưu và mở lại | Bán chịu hợp lệ, nợ cũ 0 và nợ mới 648.000 đ trước khi post. Chụp `draft`. Có thể kiểm Ctrl+Enter trên nháp đã lưu, sau khi thoát chỉnh sửa ô và đưa focus ra khỏi ô nhập. Hộp xác nhận mặc định Không. Nếu chấp nhận ghi sổ một lần trên ca phụ này, kỳ vọng tồn 7 chai/315.000 đ, AR 648.000 đ, giá vốn 585.000 đ, lãi gộp 63.000 đ và không có phiếu thu. |

### C. Quyền, phản hồi lỗi và retry trên fixture phụ

- **Admin/Cashier/Warehouse và 403.** Tạo tài khoản QA riêng và đổi mật khẩu lần đầu. Admin và Cashier mở được Bán hàng. Cashier xem chứng từ mà không thấy giá vốn. Warehouse bị chặn vào Bán hàng. QA API HTTPS riêng gọi `GET /api/v1/documents?docType=sale` với phiên Warehouse phải trả 403; chứng cứ này thuộc API publish. Nếu quan sát trường giá vốn qua API, API Admin thấy giá vốn chi tiết Posted, API Cashier bỏ các trường chi phí. Chụp `permission` với cửa sổ chính QA, tránh thông tin đăng nhập.
- **401.** Dùng tài khoản Cashier QA đã đăng nhập Desktop. Admin từ phiên riêng vô hiệu hóa đúng tài khoản Cashier QA theo quy trình thu hồi README mục J, áp dụng endpoint bán. Cashier thử tải lại Bán hàng, ghi lại Desktop về đăng nhập và HTTP GET cũ 401 nếu có probe riêng.
- **409.** Hai phiên mở một nháp QA cùng phiên bản. Phiên B sửa ghi chú và lưu trước. Phiên A sửa bản cũ và lưu, quan sát xung đột và chọn tra cứu. Ghi chú B phải còn nguyên. Khi kiểm HTTP, kỳ vọng 409 `stale_row_version`.
- **422.** Lập nháp QA ngày mai, bỏ chọn hạn nợ, lưu và thử ghi sổ từ Desktop. Mong đợi thông báo ngày tương lai và hóa đơn vẫn Nháp. Khi có log HTTP, kỳ vọng 422 `sale_future_business_date`.
- **Mất phản hồi POST sau commit.** Dùng nháp mới trên fixture phụ và relay QA như mục D. Tra cứu trước mọi retry. Nếu Desktop đọc thấy Posted thì đóng trạng thái chờ, giữ nguyên bút toán. Nếu tra cứu còn Nháp cùng rowversion mới thử lại bằng đúng key đã giữ. Bằng chứng SQL/TestServer và HTTP fixture vẫn áp dụng cho phạm vi đã chạy của chúng.

### D. Relay HTTPS dành cho đúng nháp QA #3 ngày 26/12/2026

Fixture `SalesManagement_T04_T09_20261224141914438`, nháp `#3`, ghi chú `QA09-UI-FAULT-20261226`. Snapshot `before` đã đạt. Giữ Desktop Admin kết nối trực tiếp của fixture phụ mở để launcher duy trì API. Relay chỉ bind loopback và dùng trust TLS mặc định. Nếu phiên đã dừng, chỉ khởi động lại relay khi nháp đúng ID/ghi chú vẫn chưa ghi sổ và còn đủ điều kiện nghiệp vụ.

```powershell
.\artifacts\t09-publish-fault-qa\Start-T09PublishFaultQa.ps1 -DraftId 3 -DraftNote QA09-UI-FAULT-20261226 -ListenPort 57147 -ReplayAfterLookup
```

1. Trong một Desktop publish riêng ở `https://localhost:57147`, đăng nhập Admin của fixture phụ và mở nháp #3. Ghi sổ và xác nhận đúng một lần. Kỳ vọng Desktop báo chưa xác định kết quả. Dừng trước khi Tra cứu.
2. Kiểm JSONL của đúng lượt relay có `upstream-posted-response-dropped` với status 200 và chưa có `desktop-lookup-returned-posted`. Thu `committed`. Kỳ vọng `BH-2026-000002` đã Posted, một xuất kho, một công nợ, một audit, một idempotency, counter BH tăng một và counter PT giữ nguyên.
3. Bấm **Tra cứu hóa đơn** hoặc **Tra cứu ghi sổ** trong Desktop. Kỳ vọng Desktop hiển thị `BH-2026-000002` ở trạng thái Posted chỉ đọc và kết thúc trạng thái chờ. Sau khi chuyển kết quả GET Posted cho Desktop, relay gửi đúng một replay qua API publish bằng request và key giống lần đầu. Kỳ vọng JSONL có `desktop-lookup-returned-posted` 200 rồi `qa-identical-api-replay` 200, `matchesOriginal=true` và cùng fingerprint SHA-256. Thu `replayed` sau khi thấy cả hai sự kiện.

```powershell
$qa = 'artifacts/t09-desktop-qa/SalesManagement_T04_T09_20261224141914438'
$check = Join-Path $qa 't09-ui-extra-fault-snapshot.ps1'
& $check -DocumentId 3 -Stage committed
# Sau khi Desktop tra cứu thành công và JSONL xác nhận replay:
& $check -DocumentId 3 -Stage replayed
```

Kỳ vọng `replayed` khớp toàn bộ metric của `committed`. Nếu UI hoặc JSONL lệch kết quả, lưu bằng chứng và dừng ca. Đây là lỗi được gây có chủ đích trên đường phản hồi HTTPS của relay QA. Tra cứu là thao tác Desktop, còn replay sau khi đã thấy Posted là yêu cầu API publish của relay. [Mã và hướng dẫn relay](../artifacts/t09-publish-fault-qa/README.md).
