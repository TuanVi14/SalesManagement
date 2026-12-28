# T11-C · Ma trận nghiệm thu Desktop dự kiến

Chuẩn bị ngày 28/12/2026 trong phạm vi bàn giao T11-B. Các ca dưới đây có trạng thái **NOT RUN** cho đến khi chạy trên Desktop publish kết nối API publish HTTPS và SQL Server QA qua TCP/TLS.

| Ca | Thao tác trên Desktop | Bằng chứng cần đối chiếu |
|---|---|---|
| Thu AR | Chọn công nợ bán, xem FIFO, chỉnh phân bổ, lưu và mở nháp, ghi sổ, mở lại Posted | Nháp chưa cấp PT, phân bổ đúng lựa chọn, AR giảm và quỹ tăng, không đổi tồn kho hoặc doanh thu |
| Chi AP | Chọn công nợ mua hoặc đầu kỳ, thanh toán một phần rồi thanh toán hết ở phiếu khác | AP giảm và quỹ giảm, AR của cùng đối tác giữ nguyên, không đổi tồn kho hoặc giá vốn |
| Thu khác và chi khác | Kiểm tra diễn giải, ghi sổ mỗi loại và tra cứu lại | Mỗi phiếu có một movement quỹ, không có allocation hoặc movement công nợ, cấp PT/PC khi post |
| Sổ phải thu và phải trả | Lọc theo kỳ và đối tác, phân trang, mở chứng từ nguồn được phép | Đối chiếu dư đầu/tăng/giảm/cuối với ledger trong kỳ inclusive, AR/AP độc lập, mở sổ chỉ đọc |
| Sổ quỹ | Tra cứu cả phiếu độc lập và movement hóa đơn hoặc trả hàng, lọc mục đích/đối tác/diễn giải | Tổng đúng phạm vi lọc, phân trang không đổi tổng, nguồn thiếu quyền chỉ hiện tham chiếu phù hợp |
| Phân quyền | Chạy Admin, Cashier và Warehouse trên cùng fixture QA | Cashier chỉ thu AR đủ điều kiện, Warehouse không lập phiếu, sổ chỉ hiện theo quyền, audit gắn actor đúng |
| Xung đột | Gây stale, giảm dư nợ hoặc giảm dư quỹ trước khi xác nhận post | UI yêu cầu xem lại hoặc báo lỗi, Draft còn nguyên, không phát sinh giao dịch một phần |
| Mất phản hồi POST | Dùng relay chỉ chặn phản hồi post tương ứng, tra cứu đúng ID, kiểm thử retry cùng key/payload với nhánh Draft | Phân biệt Posted và Draft, đối chiếu số phiếu/ledger/counter/idempotency, ghi sổ tối đa một lần |
| Mất phản hồi tạo nháp | Chặn đúng phản hồi tạo nháp, quay lại danh sách và đối chiếu | Không gửi lại POST tạo nháp tự động, không sinh nháp trùng |
| Bàn phím, hủy và bố cục | Kiểm Tab/Shift+Tab, F2 theo quy ước, Ctrl+S, Ctrl+Enter, mặc định Không, Escape, tooltip và resize | Ảnh theo cửa sổ QA và metadata vùng làm việc, SQL trước/sau hủy khớp |

Dùng fixture QA riêng theo lượt. Lưu PID, phiên bản publish, SHA256, HTTP đã loại dữ liệu nhạy cảm, snapshot SQL chỉ đọc và ảnh cửa sổ QA. Có thể tái sử dụng relay, capture và recovery helpers T10 sau khi giới hạn đúng route T11. Chạy publish bằng `.\scripts\publish-t11-desktop-qa.ps1`.

Độ phân giải 1366×768 là tham chiếu. DPI vật lý 125%/150% thuộc T05-B/T16.
