# Đặc tả giao diện và trải nghiệm sử dụng

SM-UI | v0.1.0 | Baseline 17/12/2026 | Cập nhật UI-08 ngày 26/12/2026 | WinForms

## 1. Nguyên tắc

Ứng dụng Desktop tiếng Việt, bảng dữ liệu dễ đọc, ưu tiên bàn phím cho nhân viên bán hàng. Phong cách mới: nền trắng/xám sáng, sidebar xanh đậm hoặc xám, điểm nhấn xanh lam, đỏ cho lỗi/âm cảnh báo, vàng cho chờ, xanh lá cho đã ghi. Tránh phụ thuộc chỉ vào màu: luôn có nhãn trạng thái. Không sao chép WESTSOFT logo, banner, biểu tượng, bố cục đặc thù, tên thương hiệu hoặc thông tin thật. Dữ liệu mẫu tự tạo. Lấy 1366×768 làm môi trường tham chiếu tương thích; cửa sổ hỗ trợ thay đổi kích thước, bố cục thích ứng với vùng làm việc khả dụng và DPI Windows, dùng dock/anchor, font hệ thống Segoe UI và tab order hợp lý. Kiểm thử thường xuyên không bắt buộc đổi độ phân giải màn hình; kiểm thử tương thích toàn bộ môi trường màn hình được thực hiện bổ sung trước phát hành. Hiển thị tiền VND phân cách hàng nghìn, lượng tối đa 6 số lẻ, ngày dd/MM/yyyy (internal ISO). Không ẩn lỗi hoặc điều khiển quan trọng sau thu phóng.

## 2. Điều hướng và khung ứng dụng

```mermaid
flowchart TD
  A["Đăng nhập"] --> B["Tổng quan"]
  B --> C["Bán / mua / trả hàng"]
  B --> D["Danh mục / kho"]
  B --> E["Công nợ / thu chi"]
  B --> F["Báo cáo / hệ thống"]
```

Khung chính: thanh tiêu đề tên cửa hàng và người dùng; sidebar theo module; nội dung tab hoặc panel điều hướng; thanh trạng thái server, thời gian cập nhật, vai trò; menu đăng xuất/đổi mật khẩu. Menu ẩn mục không có quyền; API vẫn kiểm quyền. Các nhóm Chi tiết/Bảng kê sử dụng cùng nguồn dữ liệu. Giữ vị trí lọc khi quay lại, cho tải lại rõ ràng. Không mở nhiều Form modal không cần thiết.

Danh mục T06 dùng bảng phân trang, ô tìm kiếm, bộ lọc theo tài nguyên và hộp thoại chi tiết. `CatalogRead` cho phép xem chi tiết. `CatalogWrite` cho phép lưu hoặc đổi trạng thái sau xác nhận. Khi gặp 409, giao diện yêu cầu tải lại để người dùng đối chiếu với dữ liệu mới. Đổi đơn vị cơ sở yêu cầu kiểm tra lại barcode và nhập lại hệ số theo đơn vị cơ sở mới.

## 3. Màn hình và tiêu chí UI

| ID | Màn hình | FR / Nội dung / thao tác |
|---|---|---|
| UI-01 | Đăng nhập/kết nối | FR-01/17; tên user, mật khẩu masked, URL server ở cấu hình, trạng thái kết nối, login/đổi mật khẩu; không lưu mật khẩu. |
| UI-02 | Tổng quan | FR-21; KPI doanh thu thuần ngày, số giao dịch, phải thu/trả nếu có quyền, hàng thấp; khoảng kỳ, làm mới, drill-down. |
| UI-03 | Hàng hóa | FR-02; toolbar thêm/sửa/ngừng, tìm mã/tên/barcode, lọc nhóm/loại/trạng thái. Tab Hàng hóa, Nhóm hàng và Đơn vị tính. Chi tiết có đơn vị cơ sở, đơn vị quy đổi, hệ số, barcode, giá bán và tồn tối thiểu. Giá nhập gần nhất chỉ hiển thị với `CostRead`. |
| UI-04 | Đối tác | FR-03; lọc khách/cung ứng/cả hai, mã/tên/điện thoại/khu vực/nhóm, tên tắt, địa chỉ, lịch sử quyền; không xóa có phát sinh. |
| UI-05 | Kho và thiết lập ban đầu | FR-04/17; T06 có tab Kho hàng và Danh mục quỹ, chọn kho mặc định và phương thức quỹ. T07 thực hiện mở đầu kỳ stock/AR/AP/quỹ, ngày, bảng preview, tổng, nguồn và nút xác nhận admin. |
| UI-06 | Hóa đơn bán | FR-05/09; detail/list, ngày, đối tác, địa chỉ, mã, kho, dòng hàng, ĐVT, lượng, giá, KM, tiền, CK, ghi chú, hạn nợ, nợ cũ, thanh toán, nợ mới; lưu nháp/ghi sổ/hủy/in; kiểm tra tồn. |
| UI-07 | Hóa đơn mua | FR-06/09; danh sách và nháp mua, nhà cung cấp bắt buộc, kho, hàng, đơn vị, giá mua, chiết khấu, thanh toán và AP dự kiến. Ghi sổ có xác nhận, tra cứu khi kết quả chưa rõ. In sẽ được triển khai ở nhiệm vụ sau. |
| UI-08 | Trả hàng | FR-07/08; danh sách và lọc, chọn hóa đơn và dòng gốc, xem trước qua API, lưu và ghi sổ, tra cứu khi mất phản hồi. Nghiệm thu Desktop vật lý thuộc T10-B. |
| UI-09 | Thu chi | FR-10; thu/chi, số/ngày, đối tác, diễn giải, account, tiền, khoản nợ chọn, gợi ý FIFO, nợ cũ/còn lại, ghi chú; số tiền bằng chữ nếu triển khai in; in lại. |
| UI-10 | Công nợ | FR-11; chiều AR/AP, kỳ, đối tác, số dư đầu/tăng/giảm/cuối, drill-down chứng từ và phiếu, quyền xem. |
| UI-11 | Sổ thu chi | FR-12; kỳ/account/lý do/đối tác, số dư đầu, thu chi chi tiết, cuối; xem in. |
| UI-12 | Kho và kiểm kê | FR-13/14; tồn hiện tại, cảnh báo minStock, kho/nhóm/hàng, sổ chi tiết; nháp kiểm kê số sổ/số đếm/delta/lý do; admin duyệt, conflict tải lại. |
| UI-13 | Báo cáo | FR-14/15/16; chọn báo cáo, kỳ/filter, bảng tổng + chi tiết; thẻ doanh thu, cost, gross profit, điều chỉnh riêng; chế độ xem trước, print. |
| UI-14 | Người dùng và hệ thống | FR-01/17; người dùng/roles, cập nhật quyền, đổi mật khẩu, thông tin cửa hàng, cài máy in và URL. |
| UI-15 | Sao lưu/audit/đối chiếu | FR-18/19; backup giờ/trạng thái/file, backup thủ công, cảnh báo, verify, hướng dẫn restore; log filter, sai lệch theo entity và nguồn. |
| UI-16 | Nhập dữ liệu | FR-20; chọn danh mục, tải mẫu CSV, chọn CSV/XLSX, xem giá trị gốc và chuẩn hóa, lọc hoặc xuất lỗi theo dòng, kiểm tra tổng và xác nhận commit. Lịch sử cho tra cứu trạng thái sau mất kết nối. |

## 4. Bố cục hóa đơn (UI-06, UI-07)

Thiết kế đề xuất; không phải ảnh chụp giao diện đã triển khai.

| Khu vực | Nội dung |
|---|---|
| Header | Số tạm/đã ghi; ngày; trạng thái; nút danh sách |
| Đối tác | Tìm theo mã, tên, SĐT; chọn khách lẻ; tên và địa chỉ snapshot |
| Grid | STT, kho, mã, tên hàng, ĐVT, SL, đơn giá, KM, thành tiền; hỗ trợ dòng cùng hàng/khác đơn vị |
| Summary | Tổng tiền hàng, chiết khấu %, số tiền CK, tổng sau CK, phương thức, số tiền thanh toán, dư hóa đơn, nợ cũ và nợ đối tác dự kiến |
| Footer | Ghi chú, hạn nợ, nút Lưu nháp, Ghi sổ, Xem in, In, Hủy theo quyền |

Luồng: mở hóa đơn mới → chọn đối tác (khách lẻ phải đủ tiền) → nhập mã/quét → nhập đơn vị/lượng/giá → xem tồn cập nhật → chiết khấu/thu tiền → xác nhận → chờ server → nhận số chứng từ, trạng thái Posted → cho in. Hiển thị “Dự kiến” với tính toán local và nợ cũ; server trả kết quả chính thức. Sau post khóa trường; không tự thêm bản ghi nếu timeout. Máy quét keyboard dùng field barcode + Enter; F2 tìm hàng, F3 tìm đối tác, Ctrl+S lưu nháp, Ctrl+Enter xác nhận ghi sổ (có xác nhận), Ctrl+P in, Esc đóng hộp thoại nếu không ghi. Phím tắt là đề xuất có thể tùy chỉnh, tránh kích hoạt post khi đang nhập ô. Có Enter/Tab qua các ô, focus khi lỗi.

## 5. Bộ lọc báo cáo và in

- Chọn kiểu kỳ: ngày tùy chọn, tháng, quý, năm, khoảng tháng. Tự đổi thành khoảng ngày hợp lệ, ngày bắt đầu <= ngày kết thúc. Lọc kho; tất cả/một/nhiều hàng/đối tác, vùng, nhóm, nhà cung cấp; bảng chọn có checkbox, tìm kiếm, số mục chọn; reset. Bộ lọc không có quyền bị ẩn.
- Grid có phân trang/sắp xếp cột whitelist; hiển thị tổng phía cuối/footer, ghi rõ toàn bộ kết quả lọc hay trang hiện tại. Báo cáo số lượng + giá trị theo quyền; stock detail cột ngày, nguồn, nhập SL/TT, xuất SL/TT, tồn SL/TT; tiền nợ mở chi tiết.
- In chứng từ nội bộ: tên cửa hàng, địa chỉ, mã/ngày, đối tác, dòng hàng, total/discount/paid/outstanding, trạng thái, người lập, ghi chú; bản nháp có watermark text; khổ A4 mặc định, tùy máy in; in chọn trang, xem trước, không cắt nội dung dài, số trang. In report có kỳ/kho/filter/tổng. Không tự gọi đây là hóa đơn điện tử hợp lệ.
- In dùng dữ liệu snapshot, có thể in lại khi máy in lỗi. Nếu xuất CSV cho kiểm tra thì vô hiệu nguy cơ công thức bảng tính bằng cách escape dữ liệu nguy hiểm, giữ số liệu số.

## 6. Trạng thái và thông báo

| Trạng thái | UI |
|---|---|
| Đang tải | Progress và disable nút ghi lặp; vẫn cho hủy thao tác đọc |
| Rỗng | “Chưa có dữ liệu phù hợp”, lời hướng dẫn hoặc reset |
| Validate 422 | Lỗi cạnh trường, focus đầu lỗi, giữ nháp |
| Xung đột 409 | Nêu tồn/giá/version đã đổi, tải lại dữ liệu, không tự ghi lại |
| Timeout lúc ghi | “Chưa xác định kết quả”; giữ idempotency key, tra trạng thái, disable tạo trùng |
| Mất LAN/server | Banner “Mất kết nối máy chủ”; cho giữ nháp trong bộ nhớ; không ghi, không in chứng từ chưa post |
| Mất Internet, LAN còn | Hoạt động bình thường, không coi là mất server |
| Thiếu quyền | Nêu chức năng không được cấp, không lộ dữ liệu |
| Ghi sổ thành công | Số chứng từ, trạng thái, tổng chính thức, nút in |
| Backup lỗi | Cảnh báo admin, link xem trạng thái/lý do |

## 7. Nghiệm thu UX

Đi qua luồng bán/mua/thu/kiểm kê/báo cáo/khôi phục test, các lỗi mạng/permission, kiểm tra bàn phím, DPI, tiếng Việt có dấu, độ dài tên và số tiền lớn, báo cáo in trên máy thật. Mục tiêu người dùng đã được hướng dẫn lập hóa đơn 5 mặt hàng trong 60s theo TEST_PLAN. Không khẳng định đạt trước khi đo.

UI-01 ở T05 dùng LoginForm tiếng Việt với URL HTTPS, nút Kiểm tra kết nối và mật khẩu được che. Người dùng phải hoàn tất đổi mật khẩu bắt buộc và xác thực lại trước khi vào MainForm. Đổi mật khẩu tự nguyện và đăng xuất nằm ở header của MainForm. Phiên hết hiệu lực quay về LoginForm.

MainForm dùng Segoe UI, sidebar xanh đậm và nội dung sáng. Sidebar hiển thị các nhóm được cấp quyền trong Tổng quan, Bán hàng, Mua hàng, Trả hàng, Hàng hóa, Đối tác, Kho hàng, Công nợ, Thu chi, Báo cáo và Hệ thống. Header hiển thị tên cửa hàng, tài khoản và vai trò. Thanh trạng thái hiển thị kết nối, giờ kiểm tra gần nhất, tài khoản và phiên bản. Khu vực nội dung thay đổi khi điều hướng.

UI-02 trong T05 hiển thị dấu `—` cho doanh thu hôm nay, số hóa đơn hôm nay, phải thu, phải trả, hàng sắp hết và giá trị tồn kho theo quyền phù hợp. Các nhóm nghiệp vụ mở màn hình chờ. Số liệu thực, bộ lọc kỳ, làm mới dữ liệu và drill-down của FR-21 thuộc T13. [Kết quả kiểm tra WinForms](TEST_PLAN.md#6-nghiệm-thu-t05)

T05.2 bổ sung phép thử WinForms cho không gian làm việc tương đương 1366×768 ở ba mức Scale. Tab phải đi qua trường URL, tên người dùng, mật khẩu, nút ở LoginForm, các mục điều hướng và hai nút header. Tên cửa hàng và người dùng dài dùng dấu lược, giữ chỗ cho hai nút. Các mục trạng thái phải nằm trong thanh trạng thái. Khi nghiệm thu màn hình thực, ghi `Screen.Bounds`, `WorkingArea` và `DeviceDpi` của từng form. [Quy trình màn hình](README.md#t052--nghiệm-thu-hai-pc-và-màn-hình)

### UI-07 · Giao diện thực hiện tại (21/12/2026)

WinForms có danh sách lọc ngày/trạng thái/từ khóa, xem chi tiết, tạo/lưu nháp, chọn supplier/kho/hàng/đơn vị, hỗ trợ barcode bằng bàn phím, CK số tiền hoặc %, quỹ và thanh toán/AP, ghi sổ xác nhận, tra cứu kết quả và chế độ chỉ đọc đã post. Tổng hiển thị CK nguyên đồng và tỷ lệ tương đương (2 chữ số thập phân); nháp mở lại dùng số tiền cố định, không tự suy diễn % gốc. Chưa in/hủy. Sửa thứ tự cấu hình AutoCompleteSource trước AutoCompleteMode để tránh lỗi mở editor.

Ảnh WinForms STA có HTTP giả lập: `artifacts/t08-screenshots/t08-purchase-list-populated.png`, `t08-purchase-editor.png`, `t08-purchase-posted.png`. Đã kiểm luồng mở/tra cứu/retry cùng key và khóa post. Tên dài có thể rút gọn trong ô lưới; chưa nghiệm thu đầy đủ bàn phím/scan, CK, đổi đơn vị, 401/403/409/422 và DPI vật lý với API HTTPS/SQL thật. Không coi ảnh fixture giả lập là nghiệm thu Desktop trên SQL.

### UI-07 · T08-VERIFY (21/12/2026)

Không sửa UI trong lượt chẩn đoán. API publish khởi động/bind HTTPS loopback bằng cert hiện hữu nhưng Schannel client không hoàn tất handshake, SQL TLS cũng chưa mở được. Chưa có ảnh hoặc thao tác WinForms nối HTTPS + SQL mới. Giữ ảnh T08-FINAL là bằng chứng HTTP giả lập; danh sách barcode, đơn vị, CK hai chế độ, lưu/mở nháp, Tab/Enter, tên dài, thanh toán/AP, xử lý 401/403/409/422, timeout/recovery, khóa Posted và 1366×768/DPI thực vẫn cần chủ dự án hoặc phiên ngoài sandbox kiểm từng mục trên fixture.

**Bổ sung 21/12/2026:** Windows trực tiếp đã phục hồi SQL TLS và đạt regression 100/100 (bao gồm test WinForms tự động). Việc này không xác minh UI-07 trên API publish HTTPS thật; giữ nguyên danh sách thao tác và ảnh cần bổ sung ở phần trên. T08 vẫn IN PROGRESS.

**Bổ sung 21/12/2026:** API publish HTTPS loopback live/ready đã đạt probe Windows trực tiếp và negative TLS tests. Desktop chưa được kết nối API publish thật trong bằng chứng này; nghiệm thu UI-07 vẫn pending.

**Cập nhật 21/12/2026:** regression 100/100 sau hoàn thiện fixture; hướng dẫn README mục G khởi động API publish HTTPS và Desktop trên fixture QA riêng, dữ liệu giả. Chưa nghiệm thu thao tác UI thực. Cần ảnh thực phân biệt ảnh fixture HTTP và kết quả kiểm từng mục UI-07.

**UI-07 thực trên publish HTTPS (21/12/2026):** đăng nhập, danh sách, chọn NCC/kho/quỹ, tìm barcode bằng nút, thêm dòng, lưu/mở nháp #2, xác nhận post, trạng thái Posted và tra cứu đạt. Nút Lưu nháp/Ghi sổ disabled, số lượng/đơn giá chỉ đọc. Tên dài rút gọn; chưa kiểm tooltip/khả năng đọc đầy đủ. Trong automation set đơn vị phát sinh hộp lỗi mặc định DataGridView (System.FormatException), sau đóng tiếp tục lưu đúng Chai; chưa tái hiện bằng thao tác dropdown vật lý. Nhập CK 10% qua automation chưa đạt; không tính PASS phần CK, barcode Enter, Tab, lỗi HTTP/timeout thực hoặc 1366×768/DPI. Ảnh màn hình thật đã quan sát trong phiên, chưa lưu thành PNG riêng; ảnh t08-purchase-* hiện có là HTTP fixture giả lập. T08 chưa DONE.

**UI-07 · T08-UI-FINAL (21/12/2026):** thêm SL cơ sở, tooltip tên/hệ số, thay hàng có xác nhận (giữ kho/đặt lại số lượng, giá và KM), đơn vị ngừng sử dụng đánh dấu và chặn lưu, Posted hiển thị snapshot. Binding ComboBox dùng ID long; lỗi FormatException trước đây xảy ra khi automation set caption, chưa xác nhận xảy ra khi người dùng chọn dropdown. Test STA thật của control qua SelectedValue long pass; không phải thao tác vật lý. Preview chiết khấu vượt tiền/thanh toán vượt tổng có cảnh báo, mode CK sau khi lưu là số tiền cố định. 409 stale yêu cầu tải lại, create nháp chưa rõ kết quả khóa Lập hóa đơn trong phiên. Cần kiểm lại vật lý ở 1366×768/100%, bàn phím, CK, dropdown, ảnh PNG/JSON theo README H; 125%/150% phụ thuộc T05-B/T16 nếu chưa có môi trường. UI errors 403/422/409 và retry được kiểm HTTP fixture, không mô phỏng như mạng vật lý. T08 chưa DONE.


**Cập nhật 22/12/2026:** 103/103 regression Windows trực tiếp PASS, trong đó 5 ca UI STA HTTP fixture và JWT thật/SQL mới đều PASS (TRX timestamp `20261222_115006_337`). Kết quả không xác nhận thao tác vật lý trên bản Desktop mới; tiếp tục dropdown, CK, barcode/Tab/Enter, UI 401, 1366×768/DPI và 5 PNG/JSON như README H. T08 IN PROGRESS.


**UI-07 · FINAL ACCEPTANCE (22/12/2026):** chủ dự án trực tiếp trên Desktop publish xác nhận PASS: chọn Chai/Thùng không lỗi (2 Thùng = 20 Chai), CK tỷ lệ 10% tổng450.000, Tab/Shift+Tab/Enter, tooltip tên đầy đủ. Đây là bằng chứng vật lý do owner xác nhận, không phải automation; không sửa ComboBox, CK hoặc bàn phím. Barcode Enter riêng, quy trình post mới và lỗi UI 401/timeout/recovery, 5 ảnh PNG/JSON cùng 1366×768 96dpi vẫn phải nghiệm thu. Kiểm trực tiếp trước đó đã PASS tìm mã/tên bằng nút, mở lại #15 và CK tiền preview/reload, Posted MH-2026-000010 chỉ đọc. Hồi quy 103/103 kế thừa. Xem README I và TEST_PLAN 13; T08 chưa DONE, DPI 125%/150% và LAN/SCM thuộc T05-B/T16 nếu chưa có môi trường.

**UI-07 · Đối chiếu nghiệm thu ngày 22/12/2026.** Chủ dự án xác nhận Barcode Enter tìm đúng hàng, quy đổi Thùng/Chai, chiết khấu, Tab/Shift+Tab/Enter và tooltip. Khi tra cứu bị timeout, Desktop hiển thị “Máy chủ phản hồi quá chậm. Vui lòng thử lại.” và tra cứu thành công sau khi API phục hồi. Năm cặp ảnh/metadata hiện hành đạt tại 1366 × 768, 96 DPI, Scale 100%. Nháp #15 dùng trình diễn quy đổi, chiết khấu và mở lại. Hóa đơn ID 16 dùng nghiệm thu giao dịch. [Ma trận nghiệm thu](TEST_PLAN.md#14-t08--đối-chiếu-nghiệm-thu-ngày-22122026).

**UI-07 · Thu hồi phiên ngày 23/12/2026.** Sau khi Admin vô hiệu hóa QA ID 20, Desktop quay về LoginForm, hiển thị “Phiên đăng nhập đã hết hiệu lực. Vui lòng đăng nhập lại.”, xóa mật khẩu và giữ URL cùng username. Đăng nhập lại bằng Admin và tra cứu `MH-2026-000011` đạt. Chủ dự án xác nhận phiên Admin đầu vẫn hoạt động và danh sách giữ 16 hóa đơn. Đã kiểm tra đủ ba ảnh gốc cho ca Desktop này. Lượt HTTP/SQL QA ID 23 độc lập bổ sung hai phản hồi 401 khi access token và refresh token còn hạn. QA ID 22 là bằng chứng lịch sử. Hết hạn tự nhiên **NOT RUN**. T08 **DONE**. [Ma trận nghiệm thu](TEST_PLAN.md#17-t08--nghiệm-thu-cuối-ngày-23122026).

Kiểm thử màn hình thường xuyên dùng môi trường hiện có. Kiểm thử tương thích toàn bộ môi trường màn hình được thực hiện trước phát hành. [Bằng chứng Desktop](artifacts/test-results/t08-final-closeout-20261223.md), [JSON probe mục J](artifacts/test-results/t08-revocation-http-probe-20261223.json).

### UI-06 · Hóa đơn bán trong giai đoạn C

Danh sách lọc theo số chứng từ, mã/tên khách, khoảng ngày và trạng thái, có phân trang, làm mới và mở chi tiết bằng Enter. Chi tiết hỗ trợ khách lẻ hoặc khách tìm theo mã/tên/điện thoại, tìm hàng theo mã/tên/barcode, chọn đơn vị theo ID, nhiều dòng cùng hàng, tồn khả dụng và tooltip quy đổi. Đơn vị cơ sở gợi ý giá bán từ danh mục. Khi đổi đơn vị, nhập giá bán của đơn vị mới.

- Tiền hiển thị theo VND, lượng tối đa sáu chữ số lẻ. Tổng và dư trước khi lưu có nhãn **Dự kiến**. Tổng từ nháp đã lưu và Posted có nhãn **Server**. Desktop hiển thị thời điểm đọc nợ cũ và cộng phần chưa thu để tính nợ đối tác dự kiến. Posted hiển thị nợ phát sinh của hóa đơn và số phiếu thu khi có.
- Hỗ trợ CK tiền/% và hàng khuyến mại. Khách lẻ phải đủ tiền. Khách có danh mục được thu đủ, thu một phần hoặc bán chịu. Tồn khả dụng theo kho/sản phẩm là ảnh chụp tại thời điểm truy vấn. Server kiểm tra lại khi ghi sổ.
- `F2` tìm hàng, `F3` tìm khách, `Ctrl+S` lưu, `Ctrl+Enter` mở xác nhận và `Esc` đóng theo trạng thái hiện hành. Nút ghi sổ tắt khi còn thay đổi chưa lưu. Posted chỉ đọc. In, trả hàng và đảo chứng từ thuộc nhiệm vụ sau.
- 422 đặt lỗi cạnh trường, 409 stale yêu cầu tải lại, 409 thiếu tồn yêu cầu kiểm tra dòng hàng và 401 dùng luồng đăng nhập lại chung. Khi chưa rõ kết quả ghi sổ, tra cứu trước khi thử lại với cùng key. Khi chưa rõ kết quả tạo nháp, đối chiếu danh sách trước khi mở khóa lập hóa đơn.

UI-06 đạt nghiệm thu ngày 26/12/2026 trên Desktop publish HTTPS và SQL Server thật. Ảnh thực xác nhận resize tại 96 DPI. Diễn tập mất phản hồi POST xác minh Desktop hiển thị trạng thái chưa rõ kết quả, sau đó mở bản Posted chỉ đọc qua Tra cứu. Kiểm tương thích các cấu hình DPI còn lại tiếp tục ở T05-B/T16. [Ma trận UI-06](TEST_PLAN.md#20-t09--desktop-final-acceptance-ngày-24122026), [biên bản](artifacts/test-results/t09-final-closeout-20261224.md).

## Hợp đồng backend cho UI-08

Danh sách gốc dùng nguồn Posted. Hiện đơn vị, hệ số và kho theo snapshot dòng gốc. Hiện số lượng còn trả theo đơn vị cơ sở và nhận số lượng theo đơn vị giao dịch của dòng gốc. Chi tiết nháp trả về giá trị, dự kiến đối trừ và số tiền còn phải xác nhận. Khi có tiền, yêu cầu chọn quỹ và xác nhận số tiền cùng thao tác ghi sổ. Phiên thiếu quyền thu/chi tương ứng hoặc quỹ thiếu tiền nhận lỗi và giữ nháp. Khi API báo xung đột số tiền, lượng còn trả hoặc rowversion, tải lại để đối chiếu trước khi xác nhận. Nếu mất phản hồi, tra cứu chi tiết trước khi thử lại cùng key và payload. Posted chỉ đọc. Giá vốn và chênh lệch trả mua chỉ hiện nếu API trả trường tương ứng. [API trả hàng](ARCHITECTURE.md#t10-a--backend-trả-hàng).

Khi hệ số lẻ kết hợp với lượng sát độ chính xác 6 chữ số, phần còn lại theo lượng cơ sở có thể nhỏ hơn bước nhập theo đơn vị gốc. API báo xung đột nếu lượng sau quy đổi vượt phần còn lại. Cách xử lý phần dư lượng này cần chủ dự án quyết định trước khi hỗ trợ trên UI-08.

Menu **Trả hàng** mở tab **Trả hàng bán** và **Trả hàng mua** theo quyền phiên. Lọc phiếu theo từ khóa, trạng thái và khoảng ngày. Trên phiếu mới, tìm và chọn hóa đơn gốc, nhập số lượng trên dòng snapshot rồi dùng **Xem trước**. Tổng tiền, số dư công nợ gốc, phần giảm nợ và tiền thực tế là các giá trị riêng. Khi có phát sinh tiền, chọn quỹ và xác nhận số tiền trong hộp thoại ghi sổ. Chứng từ được giữ ở nháp khi phiên thiếu quyền thu hoặc chi. Phiếu đã ghi sổ mở ở chế độ chỉ đọc.

Màn hình chờ ghi sổ hiển thị **Tra cứu phiếu**. Giao diện giữ chính ID và dữ liệu gửi qua lần đăng nhập lại trong cùng tiến trình với cùng máy chủ, cửa hàng và tài khoản. Các ca vật lý về bố cục, thao tác bàn phím, tooltip và HTTPS có checklist riêng. [Nghiệm thu T10-B trên Windows](scripts/T10-DESKTOP-QA.md).
