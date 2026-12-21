# SalesManagement — Phần mềm quản lý bán hàng

Bộ đặc tả phát triển v0.1.0 | Nền tảng T01–T05 và danh mục T06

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

T07-A đã được kiểm thử, T07-B chờ nghiệm thu tích hợp mua/bán. Danh mục nhập từ CSV UTF-8 hoặc Excel `.xlsx` qua màn hình **Nhập dữ liệu**. Màn hình **Kho hàng → Số dư đầu kỳ** cho phép nhập tay hoặc chọn tệp đầu kỳ, xem trước, ghi sổ và đối chiếu. Nhấn tải mẫu để nhận CSV theo từng loại. Dòng ví dụ trong mẫu là dữ liệu giả, cần thay hoặc xóa trước khi nhập.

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
5. Trong Windows Settings → System → Display, chọn 1366×768, chạy lần lượt Scale 100%, 125% và 150%. Mỗi lần mở lại app và kiểm Tab, Shift+Tab, Enter, tên dài, nút đổi mật khẩu/đăng xuất, sidebar, Dashboard và thanh trạng thái. Ghi độ phân giải và DPI cho từng ảnh. Hoàn nguyên display theo thiết lập ban đầu sau khi kiểm. [Đổi độ phân giải và tỷ lệ màn hình Windows](https://support.microsoft.com/en-us/windows/hardware/display-graphics/change-your-screen-resolution-and-layout-in-windows)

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
