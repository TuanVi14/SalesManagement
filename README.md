# SalesManagement — Phần mềm quản lý bán hàng

Bộ đặc tả phát triển v0.1.0 | Cập nhật T11-B ngày 28/12/2026

## Mục tiêu

Phần mềm Desktop Windows phục vụ nội bộ một cửa hàng nhỏ đa ngành, nhiều máy dùng chung dữ liệu trong mạng LAN. Tái hiện nghiệp vụ tham chiếu từ 23 ảnh WESTSOFT 6.0 với giao diện, thương hiệu và dữ liệu mẫu riêng. Mục tiêu đầu tiên là MVP chạy ổn định, sau đó phát triển các mục menu còn lại.

Khuyến nghị hiện tại: PILOT. Kiến trúc đề xuất C# + .NET 10 LTS + WinForms + ASP.NET Core Web API + EF Core + SQL Server 2025 Express, một server nội bộ. Mất Internet vẫn làm việc khi LAN/server còn hoạt động. Mất LAN hoặc server thì không ghi sổ offline trong MVP.

## Bắt đầu với Codex

Giải nén 10 tệp Markdown vào thư mục gốc của repository mới hoặc repository đúng dự án. Giữ các tài liệu cùng cấp để liên kết tương đối hoạt động. Cho Codex đọc AGENTS.md và chạy nhiệm vụ T01 trong TASKS.md; mở từng nhóm nhiệm vụ tiếp theo khi phụ thuộc đã đạt. Không yêu cầu tạo toàn bộ 48 chức năng trong một lần.

Prompt mẫu:

> Hãy đọc AGENTS.md, README.md và các tài liệu được liên kết. Kiểm tra repository hiện có và môi trường. Thực hiện T01 rồi T02 nếu điều kiện cho phép, tuân thủ phạm vi MVP và tiêu chí nghiệm thu. Tạo mã, cấu hình, migration hoặc kiểm thử đúng nhiệm vụ. Chạy những kiểm thử khả dụng, cập nhật TASKS.md bằng kết quả thực tế. Không đánh dấu phần chưa chạy trên Windows/LAN là đã đạt và không dùng dữ liệu thật.

## Danh mục tài liệu

| Tệp | Vai trò |
|---|---|
| [AGENTS.md](AGENTS.md) | Quy trình và quy tắc làm việc |
| [SRS.md](SRS.md) | Yêu cầu chức năng, phi chức năng, bản đồ 48 mục |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Cấu trúc hệ thống, API, triển khai, bảo mật |
| [DATABASE.md](DATABASE.md) | Mô hình dữ liệu logic, kiểu, khóa và chỉ mục |
| [BUSINESS_RULES.md](BUSINESS_RULES.md) | Quy tắc nghiệp vụ, công thức, tình huống biên |
| [UI_SPEC.md](UI_SPEC.md) | Màn hình, luồng thao tác và trạng thái |
| [ROADMAP.md](ROADMAP.md) | Mốc, nguồn lực, rủi ro, tiêu chí quyết định |
| [TEST_PLAN.md](TEST_PLAN.md) | Ca kiểm thử, ngưỡng nghiệm thu |
| [TASKS.md](TASKS.md) | Backlog theo phụ thuộc và kết quả thực hiện |

## Dữ kiện và mặc định chưa kiểm chứng

| Nội dung | Trạng thái |
|---|---|
| Windows Desktop, sử dụng nội bộ, đa ngành, nhiều PC trong một cửa hàng | Đã xác nhận |
| Codex là công cụ triển khai chính, chủ dự án có kiến thức lập trình cơ bản | Đã xác nhận |
| 23 ảnh tham chiếu, 5 phân hệ, 48 mục menu | Đã nhận diện |
| Ngân sách, thiết bị, số PC đồng thời, khối lượng giao dịch, thời hạn | Chưa xác định |
| Chuyển dữ liệu WESTSOFT cũ | Chưa xác định; MVP hỗ trợ nhập danh mục, tồn/nợ/số dư quỹ đầu kỳ từ CSV/Excel; chưa cam kết nhập lịch sử |
| Một kho mặc định, hỗ trợ nhiều mã kho để mở rộng; một cửa hàng; 3 vai trò | Mặc định đề xuất |
| Giá vốn bình quân gia quyền liên hoàn, không âm kho, số tiền VND, nhập liệu số lẻ | Mặc định đề xuất; đối chiếu thực tế |
| Không ghi sổ lùi ngày trước lần phát sinh đã ghi của sản phẩm/kho; xử lý bằng chứng từ hiện tại | Mặc định MVP nhằm giữ giá vốn nhất quán; kiểm chứng |
| Phương thức tiền mặt và chuyển khoản; không tích hợp ngân hàng; theo dõi số dư riêng | Mặc định đề xuất |
| Phiếu bán hàng nội bộ, không cam kết đáp ứng nghiệp vụ hóa đơn điện tử/kế toán thuế | Phạm vi MVP; kiểm tra nghĩa vụ áp dụng trước sử dụng thực tế |
| Tải thử 5 người dùng đồng thời, 10.000 hàng hóa, 100.000 dòng chứng từ | Mục tiêu thử nghiệm, điều chỉnh theo thiết bị |

## Môi trường cần thiết khi triển khai mã

- Máy Windows phù hợp với .NET SDK 10, WinForms và SQL Server 2025 Express. Kiểm tra hệ điều hành, RAM, dung lượng và hỗ trợ Microsoft trước khi cài.
- Visual Studio hỗ trợ .NET 10 hoặc công cụ dòng lệnh tương ứng; Git; SQL Server Express và công cụ quản trị SQL tùy chọn.
- Server có tên/IP ổn định trên LAN, cấu hình HTTPS với chứng chỉ tin cậy tại máy khách, tài khoản dịch vụ riêng, firewall chỉ mở cổng API nội bộ. Không để cổng DB công khai.
- Thiết bị lưu backup tách khỏi ổ chứa dữ liệu chính; máy in thực tế cho nghiệm thu.

## Build và chạy trên Windows

```powershell
dotnet --info
dotnet restore SalesManagement.sln
dotnet build SalesManagement.sln -c Release --no-restore
dotnet test SalesManagement.sln -c Release --no-build --no-restore
dotnet run --project SalesManagement.Api
dotnet run --project SalesManagement.Desktop
```

Các project nằm ở thư mục gốc và được nhóm trong solution theo `src` và `tests`. Dùng .NET SDK 10 trên Windows để build cả WinForms. Chạy `powershell -File scripts/verify.ps1` để restore, build và test liên tiếp. Nếu dùng SDK giải nén riêng, truyền thêm `-Dotnet '<đường dẫn tới dotnet.exe>'`.

## Kết nối SQL Server phát triển

Instance phát triển là `TUAN-VI\MSI`, SQL Server 2022 Developer theo thông tin môi trường. Chỉ API cần cấu hình kết nối. Ví dụ dùng Windows Authentication trong phiên PowerShell chạy API:

```powershell
$env:ConnectionStrings__SalesManagement = 'Server=TUAN-VI\MSI;Database=SalesManagement;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5'
dotnet run --project SalesManagement.Api --launch-profile https
```

Tài khoản chạy API phải có quyền trên database. Chứng chỉ của SQL Server cần có tên máy chủ phù hợp và chuỗi chứng chỉ được máy chạy API tin cậy. Kiểm tra `GET /health/live` và `GET /health/ready` qua URL HTTPS in khi API khởi động. Readiness trả 503 nếu cấu hình hoặc kết nối DB chưa sẵn sàng. Xem [quy trình quản lý schema](DATABASE.md#6-migration--kiểm-thử) trước khi chạy bất kỳ script SQL nào. Cấu hình từng môi trường và lưu thông tin xác thực ngoài repo.

### Cấu hình chứng chỉ SQL Server

Ngày 20/12/2026, sau khi chủ dự án cài chứng chỉ và khởi động lại `TUAN-VI\MSI`, kết nối SQL Server 2022 Developer `16.0.1000.6` đã qua xác minh. SQLCMD báo `encrypt_option=TRUE` trên TCP và ca EF Core đọc được catalog của `SalesManagement`. Kestrel trên HTTP loopback trả 200 cho cả `/health/live` và `/health/ready`, với kết nối API đến SQL Server vẫn dùng TLS có xác minh.

`Encrypt=True` yêu cầu kết nối mã hóa. `TrustServerCertificate=False` giữ xác minh tên máy chủ, thời hạn và chuỗi CA. Trước khi cài chứng chỉ, SQL Server dùng chứng chỉ tự sinh và client báo `The certificate chain was issued by an authority that is not trusted`. [Chẩn đoán lỗi chứng chỉ của Microsoft](https://learn.microsoft.com/en-us/troubleshoot/sql/database-engine/connect/error-message-when-you-connect)

Sau khi chủ hệ thống xác nhận chứng chỉ và thời điểm bảo trì:

1. Chuẩn bị chứng chỉ do CA tin cậy cấp với EKU `Server Authentication`, `KeySpec=AT_KEYEXCHANGE`, khóa riêng và SAN khớp tên DNS trong `Server=`. Nếu chứng chỉ chỉ có FQDN, dùng `Server=<FQDN>\MSI` trong chuỗi kết nối. `MSI` là tên instance và phần SAN là tên máy chủ. [Yêu cầu chứng chỉ SQL Server](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/certificate-requirements?view=sql-server-ver16)
2. Cài chứng chỉ vào `Local Computer > Personal` trên máy SQL và cấp quyền đọc khóa riêng cho `NT Service\MSSQL$MSI`. Cài CA gốc và CA trung gian vào kho tương ứng trên máy chạy API hoặc máy chạy kiểm thử. [Hướng dẫn cài đặt chứng chỉ](https://learn.microsoft.com/en-us/sql/database-engine/configure-windows/configure-sql-server-encryption?view=sql-server-ver16)
3. Trong SQL Server Configuration Manager, chọn `SQL Server Network Configuration > Protocols for MSI > Properties > Certificate`, chọn chứng chỉ rồi khởi động lại riêng `SQL Server (MSI)` trong thời gian đã duyệt. Xem `ERRORLOG` để xác nhận chứng chỉ được nạp. Kết nối lại với `Encrypt=True` và `TrustServerCertificate=False`, sau đó kiểm tra `/health/ready` trả 200.

### Đối chiếu catalog hiện hữu

Đặt `SALESMANAGEMENT_TEST_SQL_CONNECTION` trong phiên PowerShell chạy test. Ca `SqlServerCatalogTests` chỉ dùng `SELECT` trên system catalog để đối chiếu các cột của 35 bảng và 5 view trong model. Ca này đối chiếu tên cột cho view, và kiểm thêm kiểu, độ dài, precision, scale và nullability cho bảng. Tài khoản kiểm thử cần thấy metadata của schema. Khi biến chưa được đặt, bộ test mặc định bỏ qua ca SQL live.

```powershell
$env:SALESMANAGEMENT_TEST_SQL_CONNECTION = $env:ConnectionStrings__SalesManagement
dotnet test SalesManagement.Tests -c Release --filter FullyQualifiedName~SqlServerCatalogTests
```

## T04 · Xác thực và quản trị

API dùng `Auth__SigningKeyBase64` để ký access token. Cấp một khóa ngẫu nhiên tối thiểu 32 byte cho từng môi trường và lưu trong kho bí mật của máy chủ. Với một phiên PowerShell phát triển tạm thời, có thể đặt khóa vào môi trường của tiến trình mà không in ra màn hình:

```powershell
$key = [byte[]]::new(32)
$rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
try {
    $rng.GetBytes($key)
    $env:Auth__SigningKeyBase64 = [Convert]::ToBase64String($key)
} finally {
    $rng.Dispose()
    [Array]::Clear($key, 0, $key.Length)
}
```

### Khởi tạo quản trị viên đầu tiên

Chạy lệnh trên máy chủ với chuỗi kết nối trỏ đúng database đã bootstrap schema SQL. Tác vụ CLI thu nhận mật khẩu qua môi trường của tiến trình. Dùng kho bí mật hoặc lời nhắc cục bộ để đặt biến mật khẩu, tránh gõ mật khẩu vào lệnh có lưu lịch sử. API chạy bình thường không tự tạo tài khoản.

```powershell
$env:Auth__BootstrapUsername = '<tên đăng nhập>'
$env:Auth__BootstrapDisplayName = '<tên hiển thị>'
$env:Auth__BootstrapStoreName = '<tên cửa hàng nếu chưa có>'
$secret = Read-Host 'Mật khẩu khởi tạo' -AsSecureString
try {
    $env:Auth__BootstrapPassword = [Net.NetworkCredential]::new('', $secret).Password
    dotnet run --project SalesManagement.Api --no-launch-profile -- --bootstrap-admin
} finally {
    Remove-Item Env:Auth__BootstrapPassword -ErrorAction SilentlyContinue
    $secret.Dispose()
}
```

Tài khoản mới phải đổi mật khẩu ở lần đăng nhập đầu. Sau đó có thể tạo tài khoản, gán một trong ba vai trò, đổi trạng thái hoặc đặt lại mật khẩu qua API quản trị. Desktop nhận URL HTTPS của API tại màn hình đăng nhập. Dùng tên máy khớp chứng chỉ API, với chuỗi chứng chỉ được Windows tin cậy. Chứng chỉ HTTPS API và chứng chỉ TLS SQL Server phục vụ hai kết nối riêng.

API Settings cho phép Admin sửa tên, địa chỉ và điện thoại cửa hàng. VND và múi giờ chỉ đọc ở giai đoạn này.

### Kiểm thử T04 trên SQL Server

Bootstrap schema SQL vào một database test mới có tiền tố `SalesManagement_T04_` theo quy trình tại [DATABASE.md](DATABASE.md#nghiệm-thu-trên-database-thử-nghiệm). Bộ test tự tạo Admin giả lập cùng tài khoản thử nghiệm trên database này. Dùng mật khẩu fixture tổng hợp riêng và giữ cùng giá trị cho các lần chạy lại trên cùng database. Test xác minh database đích trước khi ghi và giữ kiểm tra TLS.

```powershell
$env:SALESMANAGEMENT_AUTH_TEST_SQL_CONNECTION = '<chuỗi kết nối database test có TLS xác minh>'
# Đặt SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD qua kho bí mật hoặc Read-Host -AsSecureString.
dotnet test SalesManagement.Tests -c Release --filter FullyQualifiedName~AuthAdministrationTests
```

## T05 · Chạy Desktop và kết nối LAN

T05-A bao gồm nền tảng Desktop, publish, HTTPS loopback và kiểm thử ở 1366×768 với DPI 100%. T05-B bao gồm DPI thực 125% và 150%, Windows Service tự khởi động, HTTPS hai PC, cô lập SQL, firewall và thử khởi động lại/hoàn tác. T06 có thể bắt đầu sau T05-A. T05-B vẫn bắt buộc trước nghiệm thu triển khai T17 và pilot T18. [Trạng thái từng nhóm](TASKS.md)

### Kiểm tra mạng chỉ đọc và phương án T05-B

Ngày 21/12/2026, profile mạng hiện hành là Public. Cả Domain, Private và Public đều bật firewall với `BlockInbound,AllowOutbound`. Rule `SQL Server TCP 1433` vẫn cho phép mọi nguồn trên cả ba profile. Instance `TUANVI` lắng nghe TCP 1433 và 55734 trên mọi giao diện IPv4/IPv6. Instance `MSI` của SalesManagement lắng nghe TCP 52246 trên mọi giao diện IPv4/IPv6. SQL Browser chạy trên UDP 1434 và TCP 2382. Chưa kiểm tra khả năng truy cập từ PC thứ hai.

Instance `MSI` đã nạp chứng chỉ Server Authentication còn hạn đến 19/12/2029. Phiên kiểm tra với `sqlcmd -E -N` xác minh chứng chỉ và SQL báo `encrypt_option=TRUE`. DMV cũng ghi nhận 83 phiên TCP cục bộ dùng `encrypt_option=FALSE` khi `ForceEncryption=0`. API publish kiểm tra thành công `/health/ready` trên fixture với `Encrypt=True;TrustServerCertificate=False`. Cần kiểm kê các ứng dụng dùng SQL, kể cả ứng dụng chạy theo lịch, trước khi sửa cấu hình dùng chung.

Các lệnh sau dùng trong cửa sổ bảo trì đã duyệt, tại console máy chủ. Chuẩn bị IP máy chủ và danh sách IP client được duyệt, đường dẫn đúng executable, bản sao cấu hình API và giá trị TCP/chứng chỉ cũ của từng instance. Người quản trị xác minh rule hiệu lực từ Group Policy và PersistentStore trước khi lưu tên nội bộ của mọi rule cần đổi. [Windows Firewall](https://learn.microsoft.com/en-us/windows-server/administration/windows-commands/netsh-advfirewall)

```powershell
Get-NetConnectionProfile
Get-NetFirewallProfile -PolicyStore ActiveStore
$sqlRules = Get-NetFirewallRule -PolicyStore ActiveStore -DisplayName 'SQL Server TCP 1433'
$sqlRules | Get-NetFirewallPortFilter
$sqlRules | Get-NetFirewallAddressFilter
$sqlRules | Get-NetFirewallApplicationFilter
$sqlRules | Get-NetFirewallServiceFilter
Get-NetTCPConnection -State Listen
netsh advfirewall export "$approvedFirewallBackup"
```

1. Xác minh LAN tin cậy tại cửa hàng rồi chuyển đúng interface sang Private bằng `Set-NetConnectionProfile -InterfaceIndex $lanInterface -NetworkCategory Private`. Giữ firewall bật và chỉ áp dụng chính sách cho mạng đã duyệt. Tạo rule API và đối chiếu các rule mở rộng sẵn có trước khi nghiệm thu.

   ```powershell
   New-NetFirewallRule -Name 'SalesManagement-HTTPS-LAN' -Direction Inbound -Action Allow `
       -Profile Private -Protocol TCP -LocalPort 7443 -LocalAddress $apiIp `
       -RemoteAddress $approvedPcIps -Program $apiExe
   ```

2. Đối chiếu ứng dụng phụ thuộc `TUANVI` trước khi thu hẹp rule 1433. Nếu có client SQL từ xa đang dùng, tạo rule thay thế theo IP, profile, cổng và chương trình đã được chủ ứng dụng duyệt, xác minh hoạt động rồi dùng `Disable-NetFirewallRule -Name $sqlAnyRuleId` cho rule rộng đã xác định chính xác. Giữ cấu hình SQL Browser trong khi còn phụ thuộc.
3. Với `MSI`, kiểm tra các ứng dụng cục bộ đang dùng cổng động và named instance. Sau khi kiểm chứng khả năng tương thích, dùng SQL Server Configuration Manager của đúng instance để đặt `Listen All = No`, bật IPv4 loopback, bỏ dynamic port, đặt cổng tĩnh còn trống và tắt các IP khác. Nếu phải duy trì client từ xa trên instance hiện tại, tách instance cho SalesManagement trước khi giới hạn listener. Kiểm riêng chứng chỉ và quyền SQL bằng tài khoản service. Cập nhật cấu hình ngoài repo với `Server=tcp:127.0.0.1,<port>;HostNameInCertificate=<DNS trong SAN>;Encrypt=True;TrustServerCertificate=False` cùng các tùy chọn xác thực đã duyệt. Sau phê duyệt dùng `Restart-Service -Name 'MSSQL$MSI'` rồi `Restart-Service -Name 'SalesManagementApi'` khi service đã cài. Khởi động lại SQL làm gián đoạn mọi phiên của instance. [TCP/IP của SQL Server](https://learn.microsoft.com/en-us/sql/tools/configuration-manager/tcp-ip-properties-ip-addresses-tab) · [Xác minh TLS của SqlClient](https://learn.microsoft.com/en-us/sql/connect/ado-net/encryption-and-certificate-validation)
4. Từ PC được duyệt, kiểm tra HTTPS readiness và đăng nhập. Từ PC ngoài danh sách kiểm tra HTTPS bị chặn. Kiểm tra cổng SQL thực tế từ cả hai nhóm máy và kiểm thử ứng dụng SQL khác theo danh sách đã duyệt. Khởi động lại host, kiểm service tự chạy, kết nối API và hành vi rollback.
5. Hoàn tác tại console bằng cấu hình API cũ và cấu hình TCP/chứng chỉ của instance đã lưu, rồi khởi động lại các service liên quan. Gỡ rule API bằng `Remove-NetFirewallRule -Name 'SalesManagement-HTTPS-LAN'`, khôi phục rule đã đổi theo ID và profile đã ghi nhận bằng `Set-NetConnectionProfile -InterfaceIndex $lanInterface -NetworkCategory Public`. Chỉ nhập toàn bộ bản policy bằng `netsh advfirewall import "$approvedFirewallBackup"` sau khi xác nhận tác động đến các rule khác. Chạy lại readiness, login và kiểm thử các ứng dụng SQL phụ thuộc.

Trên PC Windows có .NET 10 Desktop Runtime, đặt `SALESMANAGEMENT_API_URL` trong môi trường của phiên hoặc nhập URL HTTPS trên LoginForm. Development dùng URL in bởi profile `https` của API. Test trỏ tới API dùng database test riêng. Deployment dùng tên DNS nội bộ trùng SAN của chứng chỉ API, ví dụ `https://sales-api.example.internal:7443/`.

```powershell
$env:SALESMANAGEMENT_API_URL = 'https://sales-api.example.internal:7443/'
dotnet run --project SalesManagement.Desktop -c Release
```

Thử **Kiểm tra kết nối**, đăng nhập bằng tài khoản được cấp rồi xem vai trò và phiên bản ở MainForm. Tài khoản mới phải đổi mật khẩu rồi đăng nhập lại. Tổng quan hiển thị `—` cho chỉ số chưa có nguồn dữ liệu. Khi mất kết nối, thanh trạng thái hiển thị lần kiểm tra gần nhất và tự cập nhật khi API sẵn sàng.

Trên PC LAN thứ hai, xác minh DNS phân giải đúng máy chủ, chuỗi CA của API đã được Windows tin cậy và `Invoke-RestMethod https://sales-api.example.internal:7443/health/ready` trả `Healthy`. Kiểm tra đăng nhập với ba vai trò, ngắt Internet khi LAN vẫn hoạt động, rồi ngắt và nối lại LAN để quan sát trạng thái. Ghi Windows scaling 100%, 125%, 150% và độ phân giải 1366×768 khi nghiệm thu. Xem [ma trận kiểm thử](TEST_PLAN.md#6-nghiệm-thu-t05).

### T06 · Dùng và kiểm thử danh mục

- **Hàng hóa** mở các tab Hàng hóa, Nhóm hàng và Đơn vị tính. Với sản phẩm mới, chọn đơn vị cơ sở rồi thêm đơn vị quy đổi, hệ số và barcode. Tìm theo mã, tên hoặc barcode. Có thể lọc thêm theo nhóm, loại và trạng thái.
- **Đối tác** mở danh sách đối tác và nhóm. Có thể chọn đồng thời Khách hàng và Nhà cung cấp. Tìm theo mã, tên, tên tắt, điện thoại hoặc khu vực.
- **Kho hàng** mở các tab Kho hàng và Danh mục quỹ. Chọn một kho đang hoạt động làm mặc định trước khi ngừng kho mặc định cũ. Khi tạo tài khoản quỹ, chọn Tiền mặt hoặc Chuyển khoản.

`CatalogRead` mở danh mục. `CatalogWrite` cho phép thêm, sửa và đổi trạng thái. Giá nhập gần nhất dùng cột hiện hữu do nghiệp vụ mua cập nhật theo BR-04 và chỉ hiển thị cho người có `CostRead`. Khi gặp xung đột phiên bản, tải lại bản ghi trước khi lưu thay đổi. Số dư đầu kỳ và import thuộc T07.

Bộ kiểm thử SQL T06 dùng `SALESMANAGEMENT_CATALOG_TEST_SQL_CONNECTION` trỏ đến fixture riêng đã có schema T03 và một store do regression T04 khởi tạo. Dùng kết nối có `Encrypt=True;TrustServerCertificate=False`. Fixture giữ các bản ghi tổng hợp được tạo trong phép thử. Để chạy riêng kiểm thử T06 trên Windows, chọn `--filter 'FullyQualifiedName~Catalog|FullyQualifiedName~QuantityConversion'`. Đặt `SALESMANAGEMENT_TEST_SCREENSHOT_DIR` nếu cần lưu ảnh WinForms đang chạy với dữ liệu mô phỏng.

## T07 · Nhập dữ liệu và số dư đầu kỳ

T07-A và T07-B đã DONE. Ca tích hợp đầu kỳ–mua–bán đạt trên API JWT và SQL Server QA. Danh mục nhập từ CSV UTF-8 hoặc Excel `.xlsx` qua màn hình **Nhập dữ liệu**. Màn hình **Kho hàng → Số dư đầu kỳ** cho phép nhập tay hoặc chọn tệp đầu kỳ, xem trước, ghi sổ và đối chiếu. Nhấn tải mẫu để nhận CSV theo từng loại. Dòng ví dụ trong mẫu là dữ liệu giả, cần thay hoặc xóa trước khi nhập.

CSV dùng dấu phẩy ngăn cột, dấu chấm thập phân và không dùng dấu phân cách hàng nghìn. Mã, barcode và điện thoại trong Excel phải là ô văn bản để giữ số 0 ở đầu. Ngày trong tệp đầu kỳ dùng `yyyy-MM-dd`. Hệ số và số lượng có tối đa sáu chữ số thập phân, tiền VND là số nguyên. Tệp chứa công thức, macro hoặc liên kết ngoài bị từ chối. Giới hạn tệp 5 MiB, nội dung XLSX giải nén 25 MiB, tối đa 10.000 dòng danh mục và 1.000 dòng đầu kỳ.

Sau preview, xem lỗi từng dòng và xác nhận riêng để ghi. Dữ liệu được kiểm lại tại server. Khi mất phản hồi sau xác nhận, mở lịch sử hoặc tra cứu lô để xem trạng thái trước khi thử lại. Số dư đầu kỳ được ghi cùng ledger và projection. Trường hợp đối chiếu có sai lệch cần điều tra, hệ thống không tự ghi đè số dư.

T07 dùng `System.IO.Compression`, `System.Xml` và các API .NET 10 có sẵn để đọc tệp, không cần cài Microsoft Excel. Mã nguồn .NET runtime dùng giấy phép MIT. [Giấy phép .NET runtime](https://github.com/dotnet/runtime/blob/main/LICENSE.TXT)

## Publish và chuẩn bị Windows Service

```powershell
dotnet publish SalesManagement.Api -c Release -r win-x64 --self-contained false -o artifacts/publish/api
dotnet publish SalesManagement.Desktop -c Release -r win-x64 --self-contained false -o artifacts/publish/desktop
```

Server cần ASP.NET Core Runtime 10 và client cần .NET Desktop Runtime 10 đúng kiến trúc. Sao chép từng bản publish vào thư mục phiên bản riêng. Chuẩn bị DNS nội bộ, chứng chỉ server có private key trong `LocalMachine\My`, SAN đúng tên DNS, và chuỗi CA được client tin cậy. Tài khoản dịch vụ riêng có quyền `Log on as a service`, `Read & Execute` trên bản publish, `Read` trên cấu hình và khóa riêng TLS, và quyền SQL theo các thao tác API. Chỉ cấp quyền ghi thư mục publish và file cấu hình cho quản trị viên. Dùng Windows Authentication nếu phù hợp. Cấp DDL/migration cho tài khoản triển khai riêng. [Hướng dẫn Microsoft về Windows Service](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/windows-service?view=aspnetcore-10.0)

Tạo `C:\ProgramData\SalesManagement\api.json` bên ngoài thư mục publish, chỉ cho quản trị viên và tài khoản dịch vụ có quyền phù hợp trên ACL. Mẫu dưới đây chứa chỗ điền. Lấy giá trị thực từ kho bí mật, giữ ngoài Git và lịch sử lệnh. `Subject` chọn chứng chỉ trong store, còn hostname URL máy khách phải khớp SAN. Khi gia hạn, kiểm tra chứng chỉ thực tế mà API phục vụ sau khi khởi động lại. [Cấu hình HTTPS trong Kestrel](https://learn.microsoft.com/en-us/aspnet/core/fundamentals/servers/kestrel/endpoints?view=aspnetcore-10.0)

```json
{
  "AllowedHosts": "sales-api.example.internal",
  "Kestrel": {
    "Endpoints": {
      "Lan": { "Url": "https://0.0.0.0:7443" }
    },
    "Certificates": {
      "Default": {
        "Subject": "sales-api.example.internal",
        "Store": "My",
        "Location": "LocalMachine",
        "AllowInvalid": false
      }
    }
  },
  "ConnectionStrings": {
    "SalesManagement": "<chuỗi kết nối SQL xác minh TLS>"
  },
  "Auth": {
    "SigningKeyBase64": "<khóa riêng của môi trường từ kho bí mật>"
  }
}
```

`Deployment` yêu cầu đường dẫn cấu hình tuyệt đối, `AllowedHosts` tường minh, endpoint Kestrel HTTPS với chứng chỉ được cấu hình và khóa ký hợp lệ. File cấu hình ngoài được nạp sau cấu hình mặc định. Các mục nhạy cảm trong file cần giữ ACL như trên. `AllowedHosts` dùng hostname, `Url` dùng địa chỉ lắng nghe. Có thể thay `0.0.0.0` bằng địa chỉ giao diện LAN cố định.

Sau khi chủ hệ thống phê duyệt các thay đổi dịch vụ, chứng chỉ và firewall, chạy PowerShell quản trị trên server. Tạo service bằng credential của tài khoản riêng nhập qua hộp thoại Windows. Ví dụ CIDR cần thay bằng subnet hoặc danh sách PC được phép.

```powershell
$serviceCredential = Get-Credential
$binary = '"C:\Apps\SalesManagement\api\SalesManagement.Api.exe" --environment Deployment --DeploymentConfig "C:\ProgramData\SalesManagement\api.json"'
New-Service -Name SalesManagementApi -BinaryPathName $binary -Credential $serviceCredential -StartupType Automatic
New-NetFirewallRule -Name SalesManagementApi-LAN -DisplayName 'SalesManagement API LAN' `
    -Direction Inbound -Action Allow -Protocol TCP -LocalPort 7443 -Profile Private `
    -RemoteAddress '<CIDR hoặc địa chỉ PC được duyệt>'
Start-Service SalesManagementApi
Get-Service SalesManagementApi
```

Xác minh `live` và `ready` trên server và client LAN, rồi thử đăng nhập. Chỉ mở cổng HTTPS đã chọn cho phạm vi LAN đã duyệt. Kiểm tra cổng SQL thực tế bị chặn từ PC client. Nếu cần ghi Event Log riêng, tạo source `SalesManagement.Api` bằng quyền quản trị trong cùng đợt cấu hình đã duyệt. Xem Windows Event Viewer để chẩn đoán khi service không khởi động.

Khi nâng cấp, giữ bản publish cũ và cấu hình đã duyệt, dừng service, cập nhật đường dẫn binary rồi khởi động và xác minh health, login, phiên bản desktop. Nếu lỗi, dừng service, trỏ lại binary cũ với cấu hình tương thích và kiểm tra lại. Khi gỡ sau phê duyệt, dùng `Stop-Service SalesManagementApi`, `sc.exe delete SalesManagementApi` và `Remove-NetFirewallRule -Name SalesManagementApi-LAN`. Phần nghiệm thu T05 dùng database test riêng và baseline schema hiện hữu.

### T05.2 · Phép thử HTTPS và Windows Service trên máy test

PowerShell 7.4 trở lên có thể chạy phép thử chỉ mở listener loopback tạm, với Windows Authentication vào database fixture độc lập và TLS được xác minh ở cả hai kết nối. Chứng chỉ HTTPS và cấu hình tạm được dọn sau mỗi lần chạy. Kết quả gồm liveness, readiness, từ chối chứng chỉ chưa tin cậy và từ chối hostname ngoài SAN.

```powershell
./scripts/verify-t05-deployment.ps1 -SqlServer '<SQL test instance>' `
    -FixtureDatabase '<SalesManagement_T04_T05_yyyyMMddHHmmss>'
```

Để nghiệm thu SCM, chuẩn bị máy chủ test có profile Private với firewall hoạt động và chính sách chặn inbound mặc định. Xác nhận DNS và địa chỉ LAN tĩnh, chứng chỉ dành riêng cho API trong `LocalMachine\My`, chuỗi CA tin cậy trên server và client, tài khoản Windows riêng có quyền chạy service, quyền đọc binary, cấu hình và private key, cùng quyền API tối thiểu trên database test. Dùng bản publish và cấu hình JSON ngoài repo đã duyệt. Script từ chối cài trên profile hoặc firewall sai điều kiện. Xác nhận các yêu cầu tác động tường lửa với quản trị viên nếu host có SQL hoặc service khác.

```powershell
$testService = @{
    PublishDirectory = '<đường dẫn tuyệt đối đến API đã publish>'
    ConfigPath = '<đường dẫn tuyệt đối đến JSON cấu hình test>'
    ApiUrl = 'https://sales-api.example.internal:7443/'
    LanAddress = '<IPv4 LAN của server test>'
    ClientScope = '<IPv4 PC test hoặc CIDR đã duyệt>'
    ExpectedSqlDataSource = '<SQL test instance>'
    ExpectedTestDatabase = '<database fixture SalesManagement_T04_*>'
}
./scripts/manage-t05-test-service.ps1 @testService -Action Plan
```

`Plan` chỉ in đường dẫn, địa chỉ, phạm vi firewall và database test để chủ hệ thống duyệt. `-WhatIf` cũng chặn thao tác ghi. Sau phê duyệt, chạy PowerShell 7 nâng quyền và nhập credential cục bộ qua `Get-Credential`.

```powershell
./scripts/manage-t05-test-service.ps1 @testService -Action Install -ServiceCredential (Get-Credential)
./scripts/manage-t05-test-service.ps1 @testService -Action Start
./scripts/manage-t05-test-service.ps1 @testService -Action Verify
```

`Install` dùng `New-Service` với `StartupType Automatic` và `New-NetFirewallRule` chỉ cho TCP đã duyệt, chương trình API, địa chỉ server và PC test. `Start` gọi `Start-Service`. Rủi ro chính là mở cổng sai phạm vi, xung đột service/cổng hoặc thiết lập tài khoản và SQL chưa đúng. `Stop` và `Remove` dùng `Stop-Service`, `Remove-Service` và `Remove-NetFirewallRule` cho service và rule do script quản lý. Các thay đổi firewall chung, profile, tài khoản, SQL, chứng chỉ và reboot cần được duyệt riêng. [Quản lý Windows Service](https://learn.microsoft.com/en-us/powershell/module/microsoft.powershell.management/new-service?view=powershell-7) · [Quy tắc Windows Firewall](https://learn.microsoft.com/en-us/powershell/module/netsecurity/new-netfirewallrule?view=windowsserver2025-ps)

Khi thử restart, đăng nhập Desktop trên máy test, chạy `-Action Stop`, quan sát trạng thái mất kết nối, rồi chạy `-Action Start` và `-Action Verify`. Ghi kết quả qua SCM và Desktop. Để thử rollback, giữ bản publish và cấu hình cũ, dừng/gỡ bản test hiện tại qua `-Action Stop` và `-Action Remove`, rồi cài, chạy và xác minh bản cũ bằng đường dẫn tương ứng. Chỉ thử Automatic qua reboot trong cửa sổ đã phê duyệt. Gỡ service thử nghiệm qua `-Action Remove` sau khi thu bằng chứng.

### T05.2 · Nghiệm thu hai PC và màn hình

1. Chép thư mục `artifacts/publish/desktop` sang PC Windows thứ hai. Dùng .NET Desktop Runtime 10 x64 và URL HTTPS theo DNS/SAN của API test.
2. Trên PC thứ hai, chạy `Resolve-DnsName <DNS API test>`, `Test-NetConnection <DNS API test> -Port 7443` và `Invoke-RestMethod 'https://<DNS API test>:7443/health/ready'`. Đối chiếu IP với server và yêu cầu `TcpTestSucceeded=True`, `Healthy`. Dùng trình xem chứng chỉ để kiểm tên trong SAN và chuỗi CA.
3. Từ cùng PC, chạy `Test-NetConnection <máy SQL> -Port <cổng TCP SQL thực tế>` cho từng cổng SQL đang nghe, kể cả cổng động của instance test. Yêu cầu `TcpTestSucceeded=False`. Ghi cổng và nguồn probe trong biên bản. Không dùng kết quả trên server thay cho kết quả từ PC client.
4. Đăng nhập lần lượt Admin, Cashier và Warehouse bằng tài khoản test, kiểm menu, đổi mật khẩu test và đăng xuất. Ngắt đường Internet trong khi giữ mạng nội bộ, xác nhận app còn sử dụng được. Ngắt LAN ở PC client, xác nhận giao diện tiếp tục phản hồi rồi tự cập nhật sau khi nối lại. Dừng/khởi động API test qua SCM và kiểm lặp lại. Dùng fixture phiên hết hạn/thu hồi để kiểm quay về LoginForm theo T04.
5. Khi kiểm thử tương thích bổ sung trước phát hành, trên môi trường hỗ trợ, trong Windows Settings → System → Display chọn 1366×768, chạy lần lượt Scale 100%, 125% và 150%. Mỗi lần mở lại app và kiểm Tab, Shift+Tab, Enter, tên dài, nút đổi mật khẩu/đăng xuất, sidebar, Dashboard và thanh trạng thái. Ghi độ phân giải và DPI cho từng ảnh. Hoàn nguyên display theo thiết lập ban đầu sau khi kiểm. [Đổi độ phân giải và tỷ lệ màn hình Windows](https://support.microsoft.com/en-us/windows/hardware/display-graphics/change-your-screen-resolution-and-layout-in-windows)

Sau khi thực sự đổi thiết lập Windows, dùng fixture sau để xác minh kích thước màn hình và DPI mà form nhận. Mỗi lần đặt đúng giá trị `100`, `125` hoặc `150`. Chỉ ca ứng với biến môi trường kiểm DPI của màn hình và xuất hai ảnh, các ca còn lại kiểm kích thước logic.

```powershell
$env:SALESMANAGEMENT_TEST_DISPLAY_SCALE = '125'
$env:SALESMANAGEMENT_TEST_SCREENSHOT_DIR = Join-Path (Get-Location) 'artifacts/display'
dotnet test SalesManagement.Tests -c Release --filter FullyQualifiedName~CompactLayoutKeepsActionsReachableByKeyboard `
    --logger 'console;verbosity=detailed'
Remove-Item Env:SALESMANAGEMENT_TEST_DISPLAY_SCALE,Env:SALESMANAGEMENT_TEST_SCREENSHOT_DIR
```

## Nguồn kỹ thuật tham khảo

Tài liệu chính thức đã dùng để lựa chọn công nghệ (tra cứu 17/12/2026).

- [.NET support policy](https://dotnet.microsoft.com/en-us/platform/support/policy)
- [.NET SDK và phiên bản Visual Studio tương thích](https://learn.microsoft.com/en-us/dotnet/core/porting/versioning-sdk-msbuild-vs)
- [Windows Forms overview](https://learn.microsoft.com/en-us/dotnet/desktop/winforms/overview)
- [SQL Server 2025 editions and features](https://learn.microsoft.com/en-us/sql/sql-server/editions-and-components-of-sql-server-2025)
- [EF Core transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions)
- [EF Core concurrency conflicts](https://learn.microsoft.com/en-us/ef/core/saving/concurrency)
- [Xác minh chứng chỉ SQL Server trong Microsoft.Data.SqlClient](https://learn.microsoft.com/en-us/sql/connect/ado-net/encryption-and-certificate-validation)
- [ASP.NET Core Windows Service](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/windows-service?view=aspnetcore-10.0)
- [Appropriate uses for SQLite](https://www.sqlite.org/whentouse.html)

Chưa kiểm chứng tính tương thích phần cứng, máy in, mạng LAN, chi phí hoặc số liệu cửa hàng. Các tài liệu là baseline thiết kế; cập nhật khi biết thêm dữ kiện và khi triển khai thực nghiệm.

## T08 · Hóa đơn mua (cập nhật 21/12/2026)

Admin/Warehouse mở mục Mua hàng. Chọn thêm mới hoặc mở nháp; chọn nhà cung cấp, kho, tìm hàng bằng mã/tên/barcode (Enter), chọn đơn vị, nhập lượng/giá. Chọn CK theo số tiền hoặc %. Tổng dự kiến hiển thị số tiền CK và tỷ lệ tương đương; sau lưu server tính lại và khi mở nháp, CK là số tiền nguyên đồng cố định. Nếu muốn giữ % khi sửa lượng/giá, chọn lại chế độ % và nhập tỷ lệ. Nhập 0 để mua chịu; nhập tiền và quỹ khi thanh toán đủ/một phần. Lưu nháp trước rồi ghi sổ có xác nhận. Hóa đơn posted chỉ đọc. Khi mất phản hồi, tra cứu lại chính hóa đơn, không tự lập hóa đơn khác; retry giữ key của hóa đơn. In/hủy sẽ thuộc T14/T12.

Kiểm thử SQL cần fixture tổng hợp riêng có tên `SalesManagement_T04_T07_*` hoặc `SalesManagement_T04_T08_*`, schema baseline và admin fixture T04. Không dùng database nghiệp vụ:

```powershell
$env:SALESMANAGEMENT_PURCHASING_TEST_SQL_CONNECTION = '<SQL fixture riêng; Encrypt=True;TrustServerCertificate=False>'
dotnet test SalesManagement.Tests -c Release --filter FullyQualifiedName~PurchasingSqlTests --logger 'trx;LogFileName=t08-purchase-sql.trx' --results-directory artifacts/test-results
# Đặt các biến SQL test T03/T04/T06/T07 theo hướng dẫn trên trước chạy hồi quy toàn solution.
dotnet test SalesManagement.sln -c Release --logger 'trx;LogFileName=t08-full-final.trx' --results-directory artifacts/test-results
```

Publish đã tạo framework-dependent win-x64 tại `artifacts/publish/t08/api/`, `artifacts/publish/t08/desktop/`. Chạy theo hướng dẫn HTTPS Deployment hiện có, chỉ trỏ fixture test. Lượt nghiệm thu 21/12/2026 chưa mở được SQL qua TLS và probe HTTPS publish chưa khởi động thành công. Không dùng gói cho dữ liệu nghiệp vụ, không đổi trust hoặc firewall để vượt lỗi. Xem TASKS/TEST_PLAN để biết test nào chưa chạy. Không chuyển T09.

## T08-VERIFY · khôi phục nghiệm thu trên Windows (21/12/2026)

T08 chưa DONE: tiến trình hiện tại đọc được chứng chỉ và kết nối TCP 52246 nhưng SQLCMD và curl Schannel cùng lỗi 0x8009030E; nhập PFX tạm báo Access denied 0x80090010. Kestrel dùng cert localhost hiện hữu đã bind HTTPS loopback, nhưng chưa health/login. Không hạ TLS hoặc đổi chứng chỉ/SQL/firewall/service. Chính sách phiên không cho chạy ngoài sandbox; cần thực hiện các lệnh sau trong **PowerShell 7.4+ mở trực tiếp từ Windows**, không phải terminal của tác vụ hạn chế. Không cần chạy Administrator nếu quyền Windows hiện có đủ. Không tự sửa quyền khi thiếu.

### A. Kiểm tra đọc-only trước

```powershell
Set-Location 'D:\lap trinh\SalesManagement'
whoami
Get-Service -Name 'MSSQL$MSI'
Resolve-DnsName TUAN-VI
Test-NetConnection TUAN-VI -Port 52246
sqlcmd -S 'tcp:TUAN-VI\MSI' -d master -E -N -b -l 5 -Q "SET NOCOUNT ON; SELECT SERVERPROPERTY('ServerName') AS instance_name, net_transport, encrypt_option, auth_scheme FROM sys.dm_exec_connections WHERE session_id=@@SPID;"
if ($LASTEXITCODE -ne 0) { throw 'SQL TLS not verified; stop here.' }
$authDb = "SalesManagement_T04_AUTH_$(Get-Date -Format yyyyMMddHHmmssfff)"
.\scripts\new-t04-auth-fixture.ps1 -Database $authDb
.\scripts\verify-t08-local.ps1 -AuthDatabase $authDb
```

Kỳ vọng `TUAN-VI\MSI`, `TCP`, `TRUE`, auth_scheme NTLM hoặc KERBEROS (Windows Authentication). Script kiểm từng database test, 35 bảng/5 view và seed store/admin nơi cần; thông báo `PASS: all requested fixture identities, TCP/TLS and baseline counts.`. Nếu thất bại, dừng và gửi lỗi đã loại bỏ bí mật; không dùng `-C`, không sửa ForceEncryption, không restore đè DB. Script tạo fixture mới chỉ ghi schema/seed baseline vào database mới; script verify ở chế độ mặc định chỉ đọc metadata và seed. Chủ dự án đã xác minh kết nối/precheck bên ngoài sandbox trên các fixture cũ; fixture Auth mới vẫn cần kiểm chứng.

| Nhóm | Biến môi trường chính xác | Fixture dự kiến (tên từ biên bản trước, phải xác minh) |
|---|---|---|
| T03 | SALESMANAGEMENT_TEST_SQL_CONNECTION | SalesManagement_T03_20261220_001 (read-only) |
| T04 | SALESMANAGEMENT_AUTH_TEST_SQL_CONNECTION + SALESMANAGEMENT_AUTH_TEST_ADMIN_PASSWORD | SalesManagement_T04_AUTH_<timestamp> + mật khẩu mới do người vận hành chọn |
| T06 | SALESMANAGEMENT_CATALOG_TEST_SQL_CONNECTION | SalesManagement_T04_T06_20261221 |
| T07 | SALESMANAGEMENT_OPENING_TEST_SQL_CONNECTION | SalesManagement_T04_T07_20261221 |
| T08 | SALESMANAGEMENT_PURCHASING_TEST_SQL_CONNECTION | SalesManagement_T04_T07_20261221 (test guard cho phép) hoặc fixture riêng SalesManagement_T04_T08_* đã xác minh seed |

### B. Nghiệm thu tự động (chỉ sau A PASS)

```powershell
.\scripts\verify-t08-local.ps1 -AuthDatabase $authDb -RunRegression
# Nếu riêng Event Log báo Access denied, chọn logging console trong tiến trình test:
# .\scripts\verify-t08-local.ps1 -AuthDatabase $authDb -RunRegression -ConsoleOnlyLogging
# Nếu đã có fixture T08 riêng có schema/seed đúng, truyền thêm -PurchaseDatabase '<tên fixture T08>'
```

Script đọc và xác nhận mật khẩu **fixture T04 mới** qua prompt bảo mật, không dùng mật khẩu nghiệp vụ. Khi Users/Stores còn trống, test Auth tự bootstrap admin theo cơ chế hiện hữu. Restore/build Release, chạy riêng `AuthAdministrationTests` trước, sau đó `PurchasingSqlTests` và full regression chỉ nếu từng giai đoạn PASS. Các TRX có timestamp: `t04-auth-<timestamp>.trx`, `t08-verified-purchase-<timestamp>.trx`, `t08-verified-final-<timestamp>.trx` trong `artifacts/test-results/`. Giữ hai TRX kết quả 16/16 và 99/100 cũ không đổi. Không chấp nhận SKIP, không ép số lượng test cố định. Khi có FAIL, gửi TRX đã kiểm không có secret. Sau PASS cần đối chiếu thêm DocumentCounters trước/sau rollback TST-10 (assert hiện tại chưa bao phủ trực tiếp).

### C. HTTPS publish và UI thực (chỉ sau SQL TLS PASS)

Gói `artifacts/publish/t08/api` và `desktop` có sẵn. Dùng probe T05 đã sao chép giới hạn fixture ở checkpoint T08 (tạo chứng chỉ tạm, kiểm trust, tự dọn trong temp):

```powershell
& .\artifacts\checkpoints\t08-final-before\probe-published-api.ps1 `
    -SqlServer 'TUAN-VI\MSI' -FixtureDatabase 'SalesManagement_T04_T07_20261221' `
    -PublishDirectory (Resolve-Path .\artifacts\publish\t08\api).Path
```

Kỳ vọng 4 PASS: HTTPS live/ready, từ chối CA không tin cậy, từ chối hostname sai. Probe này không đăng nhập hoặc tạo chứng từ. Để chạy Desktop thật, dùng chứng chỉ localhost tin cậy hiện hữu có SAN localhost và private key được quyền đọc (không cài mới/hạ trust). Mở PowerShell trực tiếp, sau khi xác minh fixture bằng bước A, tạo cấu hình tạm ngoài repo và chạy API ở foreground:

```powershell
$work = [IO.Directory]::CreateTempSubdirectory('salesmanagement-t08-manual-')
$config = Join-Path $work.FullName 'api.json'
$listener = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback, 0)
$listener.Start(); $port = $listener.LocalEndpoint.Port; $listener.Stop()
@{
  AllowedHosts = 'localhost'
  Kestrel = @{
    Endpoints = @{ Lan = @{ Url = "https://127.0.0.1:$port" } }
    Certificates = @{ Default = @{ Subject = 'localhost'; Store = 'My'; Location = 'CurrentUser'; AllowInvalid = $false } }
  }
  ConnectionStrings = @{ SalesManagement = 'Server=tcp:TUAN-VI\MSI;Database=SalesManagement_T04_T07_20261221;Integrated Security=True;Encrypt=True;TrustServerCertificate=False;Connect Timeout=5' }
  Auth = @{ SigningKeyBase64 = [Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32)) }
} | ConvertTo-Json -Depth 8 | Set-Content -LiteralPath $config -Encoding utf8
Write-Host "Fixture only: https://localhost:$port"
try {
  & .\artifacts\publish\t08\api\SalesManagement.Api.exe --environment Deployment --DeploymentConfig $config
} finally {
  [IO.File]::Delete($config); $work.Delete()
}
```

Mở PowerShell thứ hai tại repo; nhập port đã hiển thị, chạy:

```powershell
$port = Read-Host 'Port loopback đã hiển thị'
Invoke-RestMethod "https://localhost:$port/health/live"
Invoke-RestMethod "https://localhost:$port/health/ready"
& .\artifacts\publish\t08\desktop\SalesManagement.Desktop.exe
```

Cả health phải `Healthy` với xác minh TLS mặc định. Nếu không đạt, dừng, Ctrl+C tiến trình API và không thử bỏ TLS. Trong Desktop đặt URL `https://localhost:<port>`, dùng tài khoản thử hợp lệ trong fixture T07, không dùng thông tin nghiệp vụ. Kiểm Admin/Warehouse/Cashier; dùng hàng/nhà cung cấp/kho/quỹ QA riêng, tạo nháp, mở lại, đổi đơn vị, barcode Enter, CK tiền/%, thanh toán, post một lần và tra cứu Posted; kiểm các trường UI-07 và lỗi API theo TEST_PLAN. Ghi bằng chứng 1366×768, DPI thực, ảnh chỉ dữ liệu giả lập vào `artifacts/t08-screenshots/` (tên khác các ảnh fixture giả lập cũ). Ctrl+C API và đóng Desktop sau phép thử. Cần đối chiếu ledger qua test SQL và biên bản thực trước DONE; không chuyển T09.


### D. Khôi phục fixture T04 khi không nhớ mật khẩu (21/12/2026)

Lượt Windows trực tiếp đã xác minh TLS/fixture PASS, PurchasingSqlTests 16/16 PASS, regression 99 PASS / 1 FAIL / 0 SKIP. Lỗi duy nhất là Auth đăng nhập HTTP 401 (`AuthAdministrationTests.cs`:80,330); test không reset mật khẩu admin đã tồn tại. UPDATE FailedLoginCount trong log phù hợp với login sai, nhưng trạng thái hiện tại của tài khoản chưa được kiểm do sandbox SQL vẫn lỗi 0x8009030E. Không đọc hash, không thử đoán hoặc reset fixture cũ.

Chạy truy vấn sau từ PowerShell 7.4+ trực tiếp trên Windows, chỉ đọc fixture cũ:

```powershell
sqlcmd -S 'tcp:TUAN-VI\MSI' -d 'SalesManagement_T04_20261220_001' -E -N -b -l 5 -Q "SET NOCOUNT ON; IF UPPER(CONVERT(nvarchar(128),SERVERPROPERTY('ServerName'))) <> N'TUAN-VI\MSI' OR DB_NAME() <> N'SalesManagement_T04_20261220_001' THROW 51000,'Wrong fixture',1; SELECT UsernameNormalized,IsActive,MustChangePassword,FailedLoginCount,LockoutEndUtc,CASE WHEN LockoutEndUtc > SYSUTCDATETIME() THEN 1 ELSE 0 END AS CurrentlyLocked FROM dbo.Users WHERE UsernameNormalized=N'T04-FIXTURE-ADMIN';"
```

Sau đó tạo fixture mới theo A/B. Tên bắt buộc `SalesManagement_T04_AUTH_` + 17 chữ số; nếu đã tồn tại thì dừng, chọn timestamp mới. Script bỏ phần tạo/chọn database mặc định của baseline và áp schema vào đúng tên mới, kiểm 35 bảng/5 view/seed 3 roles/21 permissions/31 links/15 units và Users/Stores rỗng; không xóa database cũ hoặc database tạo dở. Không sửa `SalesManagement.sql`. Mật khẩu mới 12–240 ký tự, nhập hai lần trong prompt của `verify-t08-local.ps1`; test Auth dùng quy trình bootstrap và đổi mật khẩu chuẩn, sau đó full regression dùng cùng mật khẩu trong tiến trình. Khi chạy lại cùng fixture, dùng đúng mật khẩu mới đã chọn; nếu không nhớ, tạo một fixture mới, không đụng fixture đã có. Không lưu mật khẩu vào script/log/Git. Phải kiểm tra Auth riêng PASS trước các bước sau. T08 vẫn IN PROGRESS tới khi đầy đủ nghiệp vụ và Desktop HTTPS thực tế được nghiệm thu; T09 TODO.

### E. Kết quả khôi phục fixture và regression (21/12/2026)

Lượt Windows trực tiếp với fixture Auth mới đã **PASS** SQL TCP/TLS (`encrypt_option=TRUE`, NTLM); Auth 3/3, Purchasing SQL 16/16, toàn bộ regression 100/100, không FAIL/SKIP. TRX timestamp `20261221_203434_420` đã được đối chiếu. Không cần tạo lại fixture hoặc nhập mật khẩu cũ để xử lý 401 lịch sử. Giữ fixture mới và mật khẩu do người vận hành chọn an toàn. Tiếp tục mục C để nghiệm thu HTTPS publish và Desktop thực; phần đối chiếu DocumentCounters trong TST-10 còn thiếu assert trực tiếp. T08 chưa DONE; xem TEST_PLAN mục 12.

### F. Probe HTTPS publish đạt (21/12/2026)

Chủ dự án đã thực hiện mục C: cả bốn phép thử HTTPS PASS. Không cần chạy lại probe chỉ để xử lý lỗi startup lịch sử. Sau bổ sung assertion DocumentCounters, chạy lại script `verify-t08-local.ps1 -AuthDatabase SalesManagement_T04_AUTH_20261221203207642 -RunRegression` với mật khẩu fixture mới đã chọn; giữ TRX timestamp mới. Tiếp tục kiểm tra login/mua qua publish HTTPS và Desktop thực theo mục C; probe sức khỏe không thay thế nghiệm thu này.

Lưu ý chạy regression: không mở đồng thời lượt test thứ hai hoặc API Desktop ghi dữ liệu vào fixture T07 đang được test. Ba class SQL/API T07/T08 nay dùng cùng xUnit collection để tránh counter SD thay đổi do test khác trong khi đối chiếu counter rollback; các kiểm thử cạnh tranh bên trong từng ca vẫn chạy song song. Sau thay đổi, chạy lại lệnh mục F, lưu TRX mới (lượt `20261221_205308_187` có 99 PASS/1 FAIL/0 SKIP, không bị ghi đè).

Nếu fixture Auth dùng nhiều lần, audit có thể vượt trang đầu vì test clock mô phỏng hết hạn session. Lỗi assertion audit `t04-auth-20261221_210113_673.trx` đã được xử lý trong test (phân trang đầy đủ và khôi phục settings trong finally); không cần xóa audit hoặc tạo lại fixture. Chạy lại lệnh mục F với mật khẩu hiện có; cần kết quả SQL thực mới để xác nhận.

### G. Nghiệm thu Desktop trên API publish HTTPS thật (21/12/2026)

Regression timestamp `20261221_210418_394` đạt Auth 3/3, Purchase 16/16 và full 100/100 (0 FAIL/SKIP), bao gồm counter rollback mới. Sau khi hoàn tất regression, chạy PowerShell 7.4+ trực tiếp trên Windows:

```powershell
Set-Location 'D:\lap trinh\SalesManagement'
.\scripts\start-t08-desktop-local.ps1 -Database SalesManagement_T04_AUTH_20261221203207642
```

Script chỉ chấp nhận tên fixture Auth riêng, xác minh SQL instance/database/TCP/TLS/schema/admin; sử dụng cert localhost hiện hữu, không tắt TLS, chỉ bind 127.0.0.1. Sau khi health live/ready đạt với trust mặc định thì chạy Desktop thật và điền URL; đăng nhập `t04-fixture-admin` bằng mật khẩu fixture mới đã đặt. Không nhập thông tin nghiệp vụ, không chạy regression cùng lúc. Đóng Desktop để script dừng API. Nếu script lỗi precheck/HTTPS, dừng và gửi lỗi, không cài cert hoặc bỏ xác minh TLS. Parse/guard tên DB đã kiểm, chưa có bằng chứng chạy thực script.

Tạo mã QA mới (không tái sử dụng hàng/quỹ đã ghi trước đó): 1 hàng cơ sở chai, barcode giả, thêm thùng quy đổi 10 chai; 1 nhà cung cấp; 1 kho; 1 quỹ tiền mặt. Qua Kho hàng → Số dư đầu kỳ, chọn ngày đầu kỳ không sau ngày mua, ghi tồn 10 chai/400.000, AP 500.000, quỹ 1.000.000. Mua hàng → Lập hóa đơn: thử tìm bằng barcode Enter, Tab/Enter, đổi đơn vị, CK %/tiền, lưu/mở nháp. Trước post đặt 10 chai × 50.000, CK 0, thanh toán 200.000 từ quỹ mới. Kỳ vọng tổng 500.000, còn phải trả 300.000. Xác nhận post, mở lại từ danh sách, không sửa được. Lưu ảnh thực (không có mật khẩu/token) ở `artifacts/t08-screenshots/` với tên mới `t08-real-*`. Kiểm tiếp quyền/lỗi/timeout theo TEST_PLAN/UI_SPEC; không coi happy path là toàn bộ nghiệm thu UI.

**Kết quả chạy mục G thực tế (21/12/2026):** WinForms publish đăng nhập trên fixture Auth QA và HTTPS localhost:57770, thực hiện thành công nháp #2, post `MH-2026-000002` / `PC-2026-000001`, tra cứu Posted, đối chiếu tồn 20 chai/900.000 đ và quỹ 800.000 đ từ lô `SD-2026-000001`. Không chạy lại post chứng từ này hoặc tái tạo đầu kỳ cùng mã QA08-2121. Còn xác minh bàn phím vật lý/CK và các tình huống lỗi, timeout, DPI, lưu ảnh thực; nếu cần giao dịch mới dùng mã QA mới và fixture riêng theo guard. Xem TEST_PLAN. Không triển khai T09.

### H. T08-UI-FINAL — kiểm lại bản Desktop mới

Đóng Desktop QA hoàn toàn trước regression (không chạy song song). Từ PowerShell 7.4+ trực tiếp Windows:

```powershell
Set-Location 'D:\lap trinh\SalesManagement'
.\scripts\verify-t08-local.ps1 -AuthDatabase SalesManagement_T04_AUTH_20261221203207642 -RunRegression
# Chỉ khi Auth, Purchasing và full regression mới đều PASS:
.\scripts\start-t08-desktop-local.ps1 -Database SalesManagement_T04_AUTH_20261221203207642
```

Không dùng lại mã QA08-2121 để mở đầu kỳ hay post lại MH-2026-000002. Có thể dùng danh mục QA đó lập nháp mới **không ghi sổ** để thử đơn vị/CK; nếu cần ghi chứng từ mới, dùng đối tượng QA mới và đủ quỹ. Dùng 2 thùng hệ số 10 × 250.000; CK10%, paid 200.000, total 450.000, AP 250.000. Đổi Chai/Thùng bằng dropdown, Tab/Shift+Tab/Enter; lưu/mở lại thấy mode số tiền 50.000. Có cột SL cơ sở và tooltip tên/hệ số, thay hàng trên dòng có xác nhận. Khi chưa rõ kết quả tạo nháp không lập lại; tra danh sách và xác nhận trước khi đăng nhập lại.

Trong ca tương thích bổ sung trước phát hành, đặt độ phân giải **thực** 1366×768 và Scale 100% nếu môi trường cho phép; không suy ra DPI qua kích thước form. Từ cửa sổ PowerShell khác, gọi từng stage khi UI hiển thị đúng nội dung, chuyển focus sang cửa sổ Desktop trong 5 giây (không chụp login/mật khẩu/token hoặc dữ liệu thật):

```powershell
.\scripts\save-t08-desktop-evidence.ps1 -Stage list
.\scripts\save-t08-desktop-evidence.ps1 -Stage unit-conversion
.\scripts\save-t08-desktop-evidence.ps1 -Stage discount
.\scripts\save-t08-desktop-evidence.ps1 -Stage draft
.\scripts\save-t08-desktop-evidence.ps1 -Stage posted
```

Script chỉ chụp cửa sổ foreground thuộc đúng executable publish, ghi PNG vật lý + JSON screenBounds/workingArea/deviceDpi, từ chối ghi đè; đọc lại ảnh để xác minh đúng stage. Nếu DPI 125%/150% không khả dụng thì ghi pending T05-B/T16. Script mới chưa chạy capture; ảnh cũ HTTP fixture không thay bằng chứng này.


**Cập nhật 22/12/2026:** Regression Windows đã PASS trên fixture Auth mới: Auth 4/4, Purchase 16/16, toàn bộ 103/103, không lỗi/skip; TRX timestamp `20261222_115006_337`. Không cần chạy lại regression chỉ để mở Desktop nếu không có thay đổi nguồn. Tiếp tục lệnh start ở mục H và lưu bằng chứng màn hình; không post lại hóa đơn cũ. T08 chưa đóng vì cần nghiệm thu UI thực bản publish mới.


### I. T08 — FINAL ACCEPTANCE (22/12/2026)

**Kết quả chủ dự án xác nhận vật lý trên Desktop publish (không phải automation):** đổi Thùng → Chai không lỗi, đổi lại Thùng 2 = 20 chai, chọn CK % nhập 10 → tổng 450.000 đ, Tab/Shift+Tab/Enter hoạt động, tooltip tên hàng đầy đủ. Kết quả này giải quyết các mục thao tác chung còn mở ở H; chưa xác nhận riêng barcode + Enter. Giữ binding/CK/bàn phím và API hiện hữu. Regression 103/103 ngày 22/12 (`20261222_115006_337`) vẫn là bằng chứng hiện hành; không chạy lại chỉ vì bổ sung tài liệu/script nghiệm thu, không chạy song song khi Desktop ghi fixture.

**Ca giao dịch mới — không sử dụng #15 hoặc mã QA08-2121.** Chỉ thực hiện trên fixture Auth QA `SalesManagement_T04_AUTH_20261221203207642` sau khi script start mục G xác nhận SQL TCP/TLS, schema/admin và HTTPS live/ready; đóng các test ghi khác. Trong PowerShell 7.4+ trực tiếp Windows, giữ cửa sổ thứ hai cho các lệnh đối chiếu:

```powershell
Set-Location 'D:\lap trinh\SalesManagement'
$db = 'SalesManagement_T04_AUTH_20261221203207642'
$qa = 'QA08-FINAL-' + (Get-Date -Format yyyyMMddHHmmss)
$qa
```

1. Với ca tương thích bổ sung trước phát hành, cài màn hình Windows Settings → System → Display: Display resolution 1366 × 768, Scale 100% (chỉ khi màn hình hỗ trợ; không đổi driver/security). Giữ nguyên DPI trong suốt phép thử. Nếu không hỗ trợ, ghi NOT RUN, không ép màn hình. 125%/150% tiếp tục T05-B/T16 nếu chưa có môi trường.
2. Tạo **bốn đối tượng mới riêng biệt ở bốn danh mục** cùng mã `$qa` (mã trong từng danh mục): hàng tên `Hàng nghiệm thu QA T08 tên tiếng Việt dài`, cơ sở Chai, barcode giả **duy nhất** tự chọn và ghi lại (ví dụ chuỗi số sinh theo timestamp, không mã hàng thật), đơn vị Thùng hệ số 10; NCC `NCC nghiệm thu QA T08` chỉ nhà cung cấp; kho `Kho nghiệm thu QA T08`; quỹ `Quỹ nghiệm thu QA T08` phương thức Tiền mặt. Không đổi kho mặc định hoặc đối tượng QA cũ. Qua Kho hàng → Số dư đầu kỳ, tạo/ghi lô QA mới cho đúng bốn đối tượng ngày hôm nay: tồn 10 chai/400.000, AP 500.000, quỹ 1.000.000. Đối chiếu lô trước khi tiếp tục.
3. Chạy phép đối chiếu **chỉ đọc** sau mở đầu kỳ, trước khi tạo hóa đơn (không dùng chung `$qa` với lượt khác):

```powershell
.\scripts\verify-t08-qa-transaction.ps1 -Database $db -CaseCode $qa -Stage before
```

4. Mua hàng → chụp `list`. Lập hóa đơn mới, chọn đúng NCC/kho QA; gõ barcode đã tạo, nhấn Enter, xác minh đúng hàng (nếu kết quả được chọn thì Enter thêm dòng theo UI). Chọn Thùng, SL 2, giá 250.000 đ/thùng. Chụp `unit-conversion` có SL cơ sở 20; chọn CK tỷ lệ 10%, thanh toán 200.000, chọn đúng quỹ QA, nhập ghi chú **chính xác `$qa`**. Chụp `discount` có gross 500.000, CK50.000/tổng450.000/AP250.000. Lưu nháp, đóng/mở lại từ danh sách, chụp `draft` (mode số tiền50.000, totals Server). Không bấm Ghi sổ nếu lệnh sau không PASS:

```powershell
.\scripts\verify-t08-qa-transaction.ps1 -Database $db -CaseCode $qa -Stage draft
```

5. Ghi sổ **một lần** hóa đơn QA mới, xác nhận, xem số MH/PC, chụp `posted`. Kiểm các trường/nút Lưu nháp/Ghi sổ bị khóa. Nếu mất phản hồi, tra chính ID nháp trước, không gửi post lại nếu đã Posted; không tạo nháp thay thế. Chạy lệnh `posted`, sau đó mở lại chứng từ từ danh sách và Tra cứu hóa đơn rồi chạy `lookup`:

```powershell
.\scripts\verify-t08-qa-transaction.ps1 -Database $db -CaseCode $qa -Stage posted
# Mở lại và tra cứu (KHÔNG ghi sổ lại):
.\scripts\verify-t08-qa-transaction.ps1 -Database $db -CaseCode $qa -Stage lookup
```

Kỳ vọng: stock 10 → 30 chai, 400.000 → 850.000 đ (bình quân 28.333,333333 đ/chai, LastPurchasePrice 22.500); AP 500.000 → 750.000; cash 1.000.000 → 800.000. Nháp không sinh ledger/counter/audit post/idempotency. Posted có đúng một stock movement +20/+450.000, debt item/movement +250.000, cash movement -200.000 từ payment liên kết, không allocation vào AP cũ; actor audit, một idempotency result, MH/PC tăng đúng một, mọi counter khác không đổi, lookup không tăng thêm. Script tạo 4 file JSON bất biến theo mã ca/stage trong `artifacts/test-results`; dừng khi FAIL, giữ bằng chứng, không sửa số dư hoặc chạy lại cùng ca để che lỗi. Đây là đối chiếu quan sát idempotency trước/sau/lookup, không gửi lại POST đã biết thành công; retry mất phản hồi sau commit đã có integration SQL PASS riêng. Script mới chỉ kiểm cú pháp + mock; chưa chạy được SQL thật trong sandbox (Schannel). Không coi mock là bằng chứng nghiệm thu.

6. **Ảnh/DPI:** gọi lần lượt script `save-t08-desktop-evidence.ps1 -Stage list|unit-conversion|discount|draft|posted` như H (một giá trị mỗi lần, focus Desktop trong 5 giây). Sau 5 ảnh, chạy `.\scripts\verify-t08-screen-evidence.ps1`. Verifier kiểm đủ PNG/JSON, 1366×768, 96 DPI 100%, kích thước PNG khớp cửa sổ; mở từng PNG để xác minh nội dung đúng stage, không có mật khẩu/token/dữ liệu thật. 0/5 cặp hiện có tại thời điểm lập biên bản; ảnh HTTP fixture/ảnh chat không thay thế.

7. **UI 401 (chỉ fixture QA):** phiên refresh có giới hạn 8 giờ, access 15 phút và Desktop tự refresh. Cách không thay đổi quyền/cấu hình: dùng phiên QA đã đăng nhập và chỉ mở một nháp không sửa, để hết hạn refresh 8 giờ (không đổi giờ hệ thống), sau đó Tra cứu; phải trở về LoginForm/thông báo hết phiên, đăng nhập lại và tra đúng chứng từ. Cách nhanh nếu đã có khả năng quản trị API: chỉ tạo một tài khoản Warehouse QA mới qua `POST /api/v1/users` (`username`, `displayName`, `roleCode: Warehouse`, `initialPassword`, `reason`), đăng nhập Desktop thứ hai cùng URL HTTPS fixture đã xác minh, đổi mật khẩu bắt buộc và mở chứng từ QA chỉ đọc. Dùng phiên admin độc lập gọi `PATCH /api/v1/users/{id}` với `isActive:false`, `reason: QA T08 UI 401` **chỉ ID của tài khoản mới**; gọi Tra cứu ở Desktop thứ hai, ghi UI hết phiên; login admin ở cửa sổ đầu vẫn hoạt động. Không sửa admin, mật khẩu hệ thống, role/permission matrix hoặc SQL trực tiếp. Không lưu token/mật khẩu vào log; mật khẩu qua prompt bảo mật. Nếu không có công cụ quản trị an toàn thì dùng cách hết hạn tự nhiên. Chỉ ghi PASS khi có quan sát GUI, không lấy JWT integration thay thế.
8. **Timeout/recovery (không đổi TLS/firewall/SQL):** chỉ dùng API QA loopback do script start tạo; không để bất kỳ post/ghi nào chạy. Xác minh PID API bằng `$port=([uri]$qaUrl).Port` (gán `$qaUrl` theo startup log) rồi `Get-NetTCPConnection -LocalAddress 127.0.0.1 -LocalPort $port -State Listen | Select-Object OwningProcess` và `Get-Process -Id <PID> | Select-Object Id,Path`; phải đúng `artifacts/publish/t08/api/SalesManagement.Api.exe`, không nhầm SQL/service. Nếu Windows Resource Monitor cho phép trên đúng process QA, mở chứng từ QA, suspend **chỉ** PID này, lập tức Tra cứu (GET timeout 8 giây) trước trạng thái offline, quan sát thông báo lỗi/khóa thao tác. Resume chính PID ngay, đợi Đã kết nối, Tra cứu lại; chạy `.\scripts\verify-t08-qa-transaction.ps1 -Database $db -CaseCode $qa -Stage recovered` để so với snapshot lookup, không có ghi mới (stage recovered chỉ chạy sau khi phục hồi). Nếu không thể suspend/resume an toàn, NOT RUN; không tắt firewall/network hoặc dừng SQL. Ca mất phản hồi sau commit và retry cùng key đã PASS trên integration SQL, không coi ca GET này là mất gói vật lý sau commit. Nếu cần kiểm timeout POST thực, lập ca riêng có đối tượng QA mới và snapshot, xác minh trạng thái sau timeout bằng tra cứu trước mọi retry; không post lại #15 hay chứng từ cũ.

Kết quả thực tế mới nhất và bước kiểm tra Desktop 401 ở mục J.


### Môi trường màn hình tham chiếu

1366 × 768 là môi trường tham chiếu tương thích. Kiểm thử thường xuyên không bắt buộc thay đổi độ phân giải màn hình của nhà phát triển: kiểm tra thay đổi kích thước cửa sổ và bố cục theo vùng làm việc khả dụng và DPI Windows trên môi trường đang có. Kiểm thử tương thích toàn bộ môi trường màn hình, bao gồm các cấu hình thực còn thiếu, được thực hiện bổ sung trước phát hành; không suy ra kết quả của cấu hình chưa chạy. Các biên bản và kết quả lịch sử bên trên giữ nguyên giá trị tại thời điểm ghi nhận.

### J. Kết quả nghiệm thu T08 ngày 22/12/2026

Ca `QA08-FINAL-20261222191554` chạy trên Desktop Windows, HTTPS và SQL Server fixture `SalesManagement_T04_AUTH_20261221203207642`. Barcode Enter, quy đổi Thùng/Chai, chiết khấu, bàn phím và tooltip đạt theo thao tác thực của chủ dự án. Hóa đơn ID 16 (`MH-2026-000011`) và phiếu chi `PC-2026-000002` khớp năm snapshot SQL. Desktop hiển thị “Máy chủ phản hồi quá chậm. Vui lòng thử lại.” khi tra cứu bị timeout. Chủ dự án tra cứu thành công sau khi API phục hồi và snapshot recovered xác nhận không ghi sổ trùng. Bộ ảnh hiện hành đạt 5/5 ở 1366 × 768, 96 DPI, Scale 100%. Nháp #15 chỉ dùng trình diễn giao diện và vẫn là nháp. Xem [ma trận và bằng chứng](TEST_PLAN.md#14-t08--đối-chiếu-nghiệm-thu-ngày-22122026).

**T08 DONE ngày 23/12/2026.** Kết hợp ca Desktop QA ID 20 có 3/3 ảnh gốc và lượt HTTP/SQL QA ID 23 độc lập theo mục J. Lượt QA ID 23 đạt HTTP 15/15, kiểm tra 8/8 và đối chiếu 13/13 bảng SQL trước/sau. Access token và refresh token còn hạn đều bị thu hồi, phiên Admin tiếp tục hoạt động. Hết hạn tự nhiên **NOT RUN**. [Biên bản nghiệm thu](artifacts/test-results/t08-final-acceptance-20261223.md).

#### Probe HTTP tự động

Khởi động API fixture bằng lệnh dưới đây trong PowerShell 7.4+ nếu API QA chưa chạy. Giữ Desktop mở để launcher giữ API hoạt động.

```powershell
.\scripts\start-t08-desktop-local.ps1 -Database SalesManagement_T04_AUTH_20261221203207642
```

Trong PowerShell thứ hai ở thư mục repo, chạy một lệnh. Nhập URL từ dòng `Desktop API URL` và mật khẩu Admin ở prompt SecureString. Chạy trên Windows trực tiếp, với fixture dành riêng cho phép thử trong thời gian probe.

```powershell
& .\scripts\verify-t08-revocation-local.ps1 -ApiUrl (Read-Host "Desktop API URL")
```

Probe thật riêng trên `https://localhost:59666` với QA Warehouse ID 22 ghi nhận 200 / 401 / 401 / 200 và access token còn hạn trước/sau thu hồi. Tài khoản QA ID 22 ở trạng thái vô hiệu hóa. [JSON probe mục J](artifacts/test-results/t08-revocation-http-probe-20261223.json). Đây là bằng chứng lịch sử. Lượt nghiệm thu QA ID 23 đã ghi đầy đủ mã HTTP, thời điểm và snapshot SQL trước/sau. [JSON](artifacts/test-results/t08-revocation-20261223_140056_585_2676e9833e344ea18a4235381795fbce.json) và [Markdown](artifacts/test-results/t08-revocation-20261223_140056_585_2676e9833e344ea18a4235381795fbce.md). Script lưu JSON và Markdown có timestamp trong `artifacts/test-results/`. Lượt probe có tài khoản Warehouse mới và chỉ xác nhận HTTP/SQL. Ba ảnh của QA ID 20 đã xác nhận ca Desktop ngày 23/12/2026. [Kết quả nghiệm thu](TEST_PLAN.md#16-t08--kiểm-chứng-http-thu-hồi-phiên).

Để kiểm tra lỗi `ApiFixtureBinding`, dùng chế độ chỉ đọc trong cùng PowerShell. Giữ launcher đang chạy và nhập URL của lần khởi động hiện tại.

```powershell
& .\scripts\verify-t08-revocation-local.ps1 -ApiUrl (Read-Host "Desktop API URL") -DiagnoseBinding
```

Kết quả JSON ghi mã guard và thông báo đã lọc khi lỗi. Chế độ này đọc listener, tiến trình và cấu hình launcher. HTTP, SQL và thao tác tài khoản đều chưa chạy. Khi guard PASS, chạy lệnh probe chính thức ở trên.

#### Quy trình Desktop và HTTP đã dùng để xác định tiêu chí

1. Giữ Desktop Admin đầu mở. Dùng PowerShell 7.4+ trực tiếp trên Windows. Nếu fixture chưa chạy, khởi động bằng `.\scripts\start-t08-desktop-local.ps1 -Database SalesManagement_T04_AUTH_20261221203207642`, đăng nhập Admin đầu và dùng đúng URL từ dòng `Desktop API URL`. Chỉ tiếp tục khi đã xác nhận URL thuộc đúng lần khởi động fixture này. Dùng terminal không bật transcript hoặc debug.
2. Trong PowerShell thứ hai tại thư mục repo, đăng nhập API bằng Admin độc lập và tạo đúng một tài khoản Warehouse QA mới. Mật khẩu được nhập tại prompt và chỉ dùng trong bộ nhớ.

```powershell
$url = (Read-Host 'Desktop API URL từ script fixture').TrimEnd('/')
if ($url -notmatch '^https://localhost:[0-9]+$') { throw 'Cần URL HTTPS localhost của fixture' }

function Connect-T08QaApi {
    param([pscredential]$Credential)
    Invoke-RestMethod -ErrorAction Stop -Method Post -Uri "$url/api/v1/auth/login" `
        -ContentType 'application/json' -Body (@{
            username = $Credential.UserName
            password = $Credential.GetNetworkCredential().Password
        } | ConvertTo-Json -Compress)
}

$admin = Connect-T08QaApi (Get-Credential -UserName 't04-fixture-admin' -Message 'Admin API của fixture')
$ah = @{ Authorization = "Bearer $($admin.accessToken)" }
$qaName = 'qa08-401-' + (Get-Date -Format 'yyyyMMddHHmmssfff')
$tmp = Read-Host 'Mật khẩu tạm QA, ít nhất 12 ký tự' -AsSecureString
$qa = Invoke-RestMethod -ErrorAction Stop -Method Post -Uri "$url/api/v1/users" `
    -Headers $ah -ContentType 'application/json' -Body (@{
        username = $qaName; displayName = 'QA T08 401'; roleCode = 'Warehouse'
        initialPassword = [Net.NetworkCredential]::new('', $tmp).Password
        reason = 'QA T08 Desktop 401'
    } | ConvertTo-Json -Compress)
Remove-Variable tmp
$qa | Select-Object id, username, isActive
$desktop = Get-Item -LiteralPath '.\artifacts\publish\t08\desktop\SalesManagement.Desktop.exe'
Start-Process -FilePath $desktop.FullName -WorkingDirectory $desktop.DirectoryName `
    -Environment @{ SALESMANAGEMENT_API_URL = $url }
```

3. Trong Desktop thứ hai, đăng nhập bằng tài khoản QA mới, hoàn thành đổi mật khẩu bắt buộc, vào **Mua hàng → Tìm** và tìm `MH-2026-000011`. Xác nhận GET đọc thành công. Giữ cửa sổ này mở để thao tác lại ngay sau PATCH.
4. Trong cùng terminal, chạy probe HTTP bằng một phiên API của tài khoản QA vừa đổi mật khẩu. Kết quả chỉ in mã HTTP, ID QA và cờ access token còn hạn.

```powershell
$qaSession = Connect-T08QaApi (Get-Credential -UserName $qaName -Message 'Mật khẩu QA sau khi đổi')
if ($qaSession.mustChangePassword) { throw 'QA chưa đổi mật khẩu' }
$qh = @{ Authorization = "Bearer $($qaSession.accessToken)" }
$docUri = "$url/api/v1/documents?docType=purchase"
$before = (Invoke-WebRequest -ErrorAction Stop -Uri $docUri -Headers $qh -SkipHttpErrorCheck).StatusCode
$userUri = "$url/api/v1/users/$($qa.id)"
$target = Invoke-RestMethod -ErrorAction Stop -Uri $userUri -Headers $ah
if ($before -ne 200 -or $target.id -ne $qa.id -or $target.username -cne $qaName `
    -or -not $target.isActive -or @($target.roleCodes).Count -ne 1 -or $target.roleCodes -notcontains 'Warehouse' `
    -or [datetimeoffset]::UtcNow -ge [datetimeoffset]$qaSession.accessTokenExpiresAtUtc) {
    throw 'Sai đối tượng hoặc phiên QA không đạt điều kiện trước khi thu hồi'
}
$disabled = Invoke-RestMethod -ErrorAction Stop -Method Patch -Uri $userUri `
    -Headers $ah -ContentType 'application/json' -Body '{"isActive":false,"reason":"QA T08 Desktop 401"}'
if ($disabled.id -ne $qa.id -or $disabled.isActive) { throw 'Chưa xác nhận vô hiệu hóa đúng QA' }
$after = (Invoke-WebRequest -ErrorAction Stop -Uri $docUri -Headers $qh -SkipHttpErrorCheck).StatusCode
$refresh = (Invoke-WebRequest -ErrorAction Stop -Method Post -Uri "$url/api/v1/auth/refresh" `
    -ContentType 'application/json' -Body (@{ refreshToken = $qaSession.refreshToken } | ConvertTo-Json -Compress) `
    -SkipHttpErrorCheck).StatusCode
$adminAfter = (Invoke-WebRequest -ErrorAction Stop -Uri "$url/api/v1/auth/me" -Headers $ah -SkipHttpErrorCheck).StatusCode
[pscustomobject]@{
    QaId = $qa.id; Before = $before; After = $after; Refresh = $refresh; AdminAfter = $adminAfter
    AccessConHan = [datetimeoffset]::UtcNow -lt [datetimeoffset]$qaSession.accessTokenExpiresAtUtc
}
Remove-Variable admin,ah,qaSession,qh
```

5. Kỳ vọng `200 / 401 / 401 / 200` và `AccessConHan=True`. Ngay sau PATCH, bấm **Tìm** lại ở Desktop QA. Ghi nhận thông báo “Phiên đăng nhập đã hết hiệu lực. Vui lòng đăng nhập lại.” và màn hình đăng nhập. Đăng nhập Desktop thứ hai bằng tài khoản hợp lệ đang hoạt động, rồi tìm lại hóa đơn. Kiểm tra Desktop Admin đầu vẫn tìm được cùng hóa đơn mà không cần đăng nhập lại. Lưu kết quả HTTP, thời điểm thao tác và quan sát Desktop vào biên bản ca 401. Probe dùng phiên API độc lập. Có thể ghép báo cáo HTTP của lượt chạy mới với bộ ảnh Desktop QA ID 20 đã xác minh. Ca thu hồi phiên trước hạn hoàn tất theo tiêu chí mục J mà không cần chờ phiên hết hạn tự nhiên.

### K. T09 · Kiểm thử backend bán hàng trên Windows

T09 **DONE** ngày 26/12/2026. Backend dùng `GET /api/v1/documents?docType=sale` để tìm và lọc, `POST /api/v1/documents` với `docType: "sale"` để lập nháp, `GET/PATCH /api/v1/documents/{id}` để đọc hoặc sửa và `POST /api/v1/documents/{id}/post` để ghi sổ. Dùng `expectedVersion` Base64 khi sửa hoặc ghi sổ và giữ `Idempotency-Key` khi thử lại ghi sổ. `GET /api/v1/stock/availability?warehouseId=...&productId=...` trả tồn theo đơn vị cơ sở tại thời điểm đọc.

Chạy PowerShell 7.4+ trên Windows có SQL Server QA và kết nối TCP/TLS đã được xác minh.

```powershell
.\scripts\verify-t09-local.ps1
```

Runner restore/build Release, tạo fixture riêng tên `SalesManagement_T04_T09_<timestamp>` từ baseline SQL, kiểm tra instance/TCP/TLS/schema và chạy `SalesSqlTests`. Fixture giữ lại để đối chiếu. Có thể chỉ định fixture QA đã tạo bằng `-Database <tên-fixture> -UseExistingFixture`. TRX được lưu theo timestamp ở `artifacts/test-results/`. Runner coi test không chạy hoặc SKIP là chưa đạt.

Lượt chốt backend ngày 23/12/2026 đạt **13/13 T09 SQL** trên fixture riêng qua TCP/TLS và **103/103 hồi quy**. T07-B đã đạt tích hợp API đầu kỳ–mua–bán. [Báo cáo backend](artifacts/test-results/t09-backend-acceptance-20261223.md), [TRX T09](artifacts/test-results/t09-sales-sql-20261223_142027_787_644204be813c4167951907e11c6fdf7f.trx) và [TRX hồi quy](artifacts/test-results/t09-regression-sql-20261223_141650_239.trx).

### L. T09 · Nghiệm thu Desktop UI-06

Chọn **Bán hàng** bằng phiên có quyền `SalePost`. Lọc danh sách, mở hóa đơn hoặc lập nháp mới. `F2` tìm hàng, `F3` tìm khách, `Ctrl+S` lưu nháp và `Ctrl+Enter` mở hộp xác nhận ghi sổ. Sau mất phản hồi ghi sổ, dùng **Tra cứu ghi sổ**. Chỉ thử lại khi máy chủ vẫn trả đúng phiên bản nháp đã gửi. Desktop giữ mã giao dịch qua đăng nhập lại cùng máy chủ và tài khoản trong tiến trình hiện tại.

WinForms STA chạy với HTTP fixture bằng lệnh sau. Lưu ảnh tự động trong thư mục riêng với ảnh Desktop tương tác.

```powershell
$stamp = Get-Date -Format yyyyMMdd_HHmmss_fff
$results = Join-Path (Get-Location) "artifacts/test-results/t09-ui06-$stamp"
dotnet test SalesManagement.Tests -c Release --filter 'FullyQualifiedName~WinFormsT09Tests' --logger "trx;LogFileName=ui06.trx" --results-directory $results --environment "SALESMANAGEMENT_TEST_SCREENSHOT_DIR=$(Join-Path $results 'screenshots')"
```

Quy trình Windows dùng bản publish win-x64, fixture QA riêng, seed đầu kỳ 20 chai/900.000 đ, guard HTTPS và SQL TCP/TLS. Ca `BH-2026-000001` đạt năm snapshot `before`, `draft`, `posted`, `lookup` và `recovered`. Nghiệm thu UI-06 đã hoàn tất trên Desktop publish, gồm resize trên màn hình hiện tại, quyền, thu hồi phiên và phục hồi sau mất phản hồi POST trên fixture phụ. T10 **READY** về phụ thuộc. [Quy trình nghiệm thu UI-06](scripts/T09-DESKTOP-QA.md), [biên bản closeout](artifacts/test-results/t09-final-closeout-20261224.md).
## T10-A · Kiểm thử backend trả hàng

T10-A **DONE** sau khi đối chiếu lượt Windows của chủ dự án `20261226135034927`. [Biên bản closeout](artifacts/test-results/t10-a-closeout-20261226.md).

Trên Windows, từ thư mục gốc repo, chạy bằng PowerShell 7.4 trở lên.

```powershell
.\scripts\verify-t10-local.ps1
```

Script build Release, xác minh instance SQL QA và kết nối TCP mã hóa có kiểm tra chứng chỉ, sau đó tạo fixture riêng cho nhóm trả hàng, bán và xác thực của lượt chạy. Các ca hồi quy catalog, đầu kỳ và mua dùng fixture QA hiện hành đã được xác minh danh tính và schema. Tên fixture mới, log build/TLS, TRX nhóm trả hàng và TRX hồi quy mang cùng timestamp trong `artifacts/test-results`. Một fixture lỗi được giữ lại để đối chiếu. Lượt chạy dừng trước mọi test ghi khi guard thất bại, và báo lỗi nếu thiếu hoặc bỏ qua ca bắt buộc.

API trả hàng nằm dưới `/api/v1/documents/returns/{sale|purchase}`. Khi ghi sổ, gửi `Idempotency-Key`, `expectedVersion` và, nếu có khoản tiền thực tế, `cashAccountId` cùng `confirmedRefundAmount`. Sau khi mất phản hồi, dùng GET chi tiết để tra cứu rồi mới thử lại bằng đúng key và payload. [Hợp đồng API](ARCHITECTURE.md#t10-a--backend-trả-hàng) và [ma trận nghiệm thu](TEST_PLAN.md#t10-a--nghiệm-thu-backend-trả-hàng).

## T10-B · Nghiệm thu Desktop trả hàng

T10-B và T10 **DONE** ngày 28/12/2026. T05-B **BLOCKED**. [Biên bản closeout T10](artifacts/test-results/t10-final-closeout-20261228.md)

Runner tự động chạy trên Desktop publish qua HTTPS loopback và SQL Server QA.

```powershell
.\scripts\verify-t10-desktop-e2e.ps1 -Plan
.\scripts\verify-t10-desktop-e2e.ps1 -Run
.\scripts\verify-t10-desktop-e2e.ps1 -Plan -Group Advanced
.\scripts\verify-t10-desktop-e2e.ps1 -Run -Group Advanced
.\scripts\verify-t10-desktop-e2e.ps1 -Run -Group Security
.\scripts\verify-t10-desktop-e2e.ps1 -Run -Group Recovery
```

`-Group` chọn phạm vi chạy, mặc định là `Standard`. `-Scenario` chọn một hoặc nhiều ca cụ thể. `-Database` nhận fixture T10 đã bootstrap cho ca chuẩn, còn các ca mở rộng dùng fixture mới. `-KeepDesktopOpen` giữ phiên để kiểm tra. Trạng thái từng ca nằm trong `artifacts/t10-desktop-e2e/<timestamp>/summary.md`. [Chi tiết cách chạy và tiêu chí](scripts/T10-DESKTOP-QA.md#chạy-bộ-tự-động).

Đã đối chiếu 18 ca Desktop publish qua các lượt riêng, gồm Standard 4, Advanced 6, Security 4 và Recovery 4, với 90 snapshot SQL, 65 PNG có metadata và hồi quy kế thừa 164/164. Resize và tooltip đạt ở DPI 96. DPI 125%/150%, LAN hai PC và Windows Service/SCM vẫn thuộc T05-B. [Các lượt có bằng chứng](scripts/T10-DESKTOP-QA.md#kết-quả-nghiệm-thu-mở-rộng)

Chạy từ gốc repo trong PowerShell 7.4+ trên Windows. Dùng fixture mới cho từng ca nghiệm thu.

```powershell
.\scripts\publish-t10-desktop-qa.ps1
$db = 'SalesManagement_T04_T10_' + [datetime]::UtcNow.ToString('yyyyMMddHHmmssfff')
.\scripts\new-t09-desktop-fixture.ps1 -Database $db -QaSuite T10
.\scripts\start-t09-desktop-local.ps1 -Database $db -QaSuite T10
```

Menu **Trả hàng** bật tab theo quyền. Làm theo từng ca thu/chi và đối trừ công nợ, kèm bước thu snapshot SQL chỉ đọc và ảnh thao tác thực. [Hướng dẫn và kết quả kỳ vọng](scripts/T10-DESKTOP-QA.md).

## T11-A · Backend thu chi và công nợ

T11-A **DONE** ngày 28/12/2026 với 7/7 ca SQL QA TCP/TLS và 171/171 ca hồi quy tại thời điểm bàn giao. Bộ SQL bổ sung trước T11-B đạt 13/13. [Bằng chứng nghiệm thu T11-A](TEST_PLAN.md#t11-a--nghiệm-thu-backend-ngày-28122026), [TRX SQL bổ sung](artifacts/test-results/t11-payments-20261228120204139.trx)

API hỗ trợ ghi nháp và ghi sổ phiếu thu AR, chi AP, thu khác, chi khác, tra cứu khoản nợ còn dư và gợi ý FIFO. Sổ công nợ và quỹ đọc từ ledger theo kỳ và quyền hiện hành. [Hợp đồng và phạm vi quyền](ARCHITECTURE.md#t11-a--thu-chi-và-công-nợ)

Chạy nghiệm thu từ thư mục gốc trong PowerShell 7.4+ trên Windows. Bộ đầy đủ dùng SQLCMD và SQL QA TCP/TLS. Script build Release, tạo fixture QA riêng và lưu TRX vào `artifacts/test-results`. Dùng `-SqlOnly` cho bộ SQL T11-A và `-DesktopOnly` cho bộ WinForms STA.

```powershell
.\scripts\verify-t11-local.ps1
```

## T11-B · Desktop thu chi và công nợ

T11-B **DONE** ngày 28/12/2026. STA 26/26, SQL 13/13, hồi quy 203/203 và Release 0 cảnh báo, 0 lỗi. [Kết quả kỹ thuật](TEST_PLAN.md#t11-b--kiểm-thử-desktop-ngày-28122026)

Mở **Thu chi** để xem phiếu và sổ quỹ theo quyền. Mở **Công nợ** để tra riêng phải thu và phải trả. Với phiếu thanh toán công nợ, có thể lấy gợi ý FIFO từ máy chủ rồi điều chỉnh phân bổ trên nháp. Khi chưa rõ kết quả ghi sổ, dùng **Tra cứu ghi sổ** để mở đúng phiếu.

Tạo gói Windows x64 bằng `.\scripts\publish-t11-desktop-qa.ps1`. Mỗi lượt lưu API, Desktop và SHA256 vào thư mục theo timestamp dưới `artifacts/publish/t11`. [Ma trận Desktop publish cho T11-C](scripts/T11-DESKTOP-QA.md)
