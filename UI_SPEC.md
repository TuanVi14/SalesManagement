# Đặc tả giao diện và trải nghiệm sử dụng

SM-UI | v0.1.0 | 17/12/2026 | WinForms; giao diện riêng

## 1. Nguyên tắc

Ứng dụng Desktop tiếng Việt, bảng dữ liệu dễ đọc, ưu tiên bàn phím cho nhân viên bán hàng. Phong cách mới: nền trắng/xám sáng, sidebar xanh đậm hoặc xám, điểm nhấn xanh lam, đỏ cho lỗi/âm cảnh báo, vàng cho chờ, xanh lá cho đã ghi. Tránh phụ thuộc chỉ vào màu: luôn có nhãn trạng thái. Không sao chép WESTSOFT logo, banner, biểu tượng, bố cục đặc thù, tên thương hiệu hoặc thông tin thật. Dữ liệu mẫu tự tạo. Hỗ trợ 1366×768 làm mục tiêu tối thiểu đề xuất, DPI 100–150%, bố cục dock/anchor, font hệ thống Segoe UI, tab order hợp lý; test trên máy thật. Hiển thị tiền VND phân cách hàng nghìn, lượng tối đa 6 số lẻ, ngày dd/MM/yyyy (internal ISO). Không ẩn lỗi hoặc điều khiển quan trọng sau thu phóng.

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
| UI-07 | Hóa đơn mua | FR-06/09; giống UI-06, nhà cung cấp bắt buộc, giá mua, AP và thanh toán; phân biệt rõ nhập và bán. |
| UI-08 | Trả hàng | FR-07/08; tìm hóa đơn gốc, chọn dòng, lượng còn trả, giá trị đối trừ, hoàn tiền, kho; preview tác động, lý do, post. |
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
