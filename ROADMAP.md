# Lộ trình triển khai và thẩm định

SM-PLAN | v0.1.0 | 17/12/2026 | PILOT

## 1. Chiến lược

Codex đảm nhiệm phần lớn lập trình, kiểm thử tự động và tài liệu. Chủ dự án quyết định nghiệp vụ, cung cấp thiết bị/mẫu dữ liệu được phép, kiểm thử thực tế. Không ấn định lịch khi chưa biết thời gian rà soát, cấu hình máy, thời gian Codex và lưu lượng. Dữ liệu/chi phí chưa xác định; đề xuất tối thiểu có thể dùng máy chính hiện có nếu đạt kiểm thử. Không coi năng lực Codex là cam kết tiến độ. Đo tốc độ từ G1–G2 rồi mới dự báo mốc.

| Phương án | Chi phí/độ phức tạp | Hiệu quả | Rủi ro |
|---|---|---|---|
| Tiếp tục công cụ hiện có | Không có chi phí phát triển mới; chi phí hiện tại chưa rõ | Nhanh nhất nếu đã đáp ứng nhu cầu | Phụ thuộc hiện trạng, khả năng cải tiến chưa biết |
| MVP WinForms + API + SQL (đề xuất) | Trung bình; cần server ổn định, kiểm thử | Nhiều máy nội bộ, quy tắc tập trung | Sai nghiệp vụ, phụ thuộc server, công sức bảo trì |
| Tạo mọi chức năng 48 mục ngay | Cao và khó dự báo | Nhiều tính năng sớm nếu thành công | Phạm vi phình, khó kiểm thử, lãng phí |

## 2. Giai đoạn, mốc và trách nhiệm

| Gate | Phạm vi | Nhiệm vụ | Nghiệm thu/điều kiện tiếp |
|---|---|---|---|
| G0 | Đặc tả baseline | T01 | 10 tài liệu sẵn sàng; giả định/chưa xác định rõ; tập trung MVP |
| G1 | Nền tảng kỹ thuật | T02–T05 | Build, test smoke, schema, auth; hai máy gọi API qua LAN/HTTPS thật hoặc ghi rõ test thực tế pending; kiểm tra phục vụ khi ngắt Internet |
| G2 | Luồng mua/bán dọc | T06–T09 | Danh mục, đầu kỳ, mua/bán, thanh toán; ledger/projection khớp, TST-01–10 liên quan đạt; benchmark sơ bộ |
| G3 | Nghiệp vụ đầy đủ | T10–T14 | Trả hàng, thu chi, công nợ, kiểm kê, hủy, báo cáo, in; pass test nghiệp vụ và đồng thời, không data corruption |
| G4 | Vận hành | T15–T17 | Backup/restore test, phân quyền, test tải, installer, hướng dẫn cài 2+ PC, zero lỗi nghiêm trọng |
| G5 | Pilot cửa hàng | T18 | Tối thiểu 2 tuần thử nghiệm có nhật ký; đối chiếu sổ kho/nợ/quỹ mỗi ngày; RPO/RTO thực đo; chủ dự án xác nhận Go/Revise/Hold |
| G6 | Mở rộng | Backlog T19+ | Ưu tiên V1.1/V1.2, thay đổi SRS và test trước mở phạm vi |

Codex thực thi T02–T17, báo log và kết quả. Chủ dự án chọn dữ liệu mẫu được phép, kiểm tra thiết bị, nhận xét thao tác, xác minh nghiệp vụ. T18 cần người sử dụng thực tế. T01 xác nhận yêu cầu còn mở nhưng các mặc định có thể dùng ngay cho dev/test; không trì hoãn phần không phụ thuộc. Không chạy dữ liệu thật nếu thiếu backup, kiểm tra quyền hoặc giao dịch nhất quán.

## 3. Ước tính tham chiếu và ngân sách

Ước tính trước khi xác nhận Codex là 200–300 giờ tự học/lập trình một người, chỉ dùng làm tham chiếu, không phải giờ Codex hoặc cam kết. Đo số giờ chủ dự án rà soát, số vòng sửa, tỷ lệ test đạt, công việc còn lại tại G2; dự báo thời gian = tổng công sức còn lại/khả năng thực hiện mỗi tuần + pilot. Mỗi giai đoạn có kết quả chạy được, đối chiếu được.

Ngân sách chưa biết, không bịa giá. Bảng thu thập khi có báo giá hoặc tài nguyên.

| Hạng mục | Căn cứ tính |
|---|---|
| Thiết bị server/client | Máy hiện có đủ dùng hay cần mua/nâng cấp |
| LAN/router, thiết bị backup, UPS | Số lượng × giá có báo giá |
| Công cụ/giấy phép | Xác minh quyền sử dụng thực tế, chi phí hiện có hoặc tăng thêm |
| Phát triển/rà soát | Thời gian chủ dự án/Codex, người hỗ trợ nếu có |
| Vận hành | Điện, bảo trì, ổ backup, hỗ trợ sau triển khai |
| Dự phòng | Tỷ lệ trên chi phí xác định sau khi pilot |

Đo lợi ích nội bộ bằng giảm thời gian xử lý, sai lệch đối chiếu và thời gian báo cáo. Công thức tiết kiệm giờ/tháng = (thời gian cũ - mới) × lượt giao dịch + thời gian báo cáo giảm; thu thập baseline trước pilot. ROI chỉ tính khi có chi phí và lợi ích thực, không suy ra xác suất thành công.

## 4. Sổ rủi ro (ước tính sơ bộ, 1–5)

| ID | Nguyên nhân | Khả năng | Ảnh hưởng | Điểm | Dấu hiệu | Phòng ngừa / ứng phó | Phụ trách |
|---|---|---:|---:|---:|---|---|---|
| R1 | Quy tắc giá vốn/quy đổi chưa rõ | 4 | 5 | 20 | Báo cáo lệch dòng/giá trị | Đối chiếu mẫu, test BR; tạm dừng post thật, sửa baseline và migration có kiểm soát | Chủ dự án/Codex |
| R2 | Nhiều PC ghi cùng dữ liệu | 4 | 5 | 20 | Tồn âm, trùng hóa đơn | Atomic conditional update, idempotency, test load; dừng ghi, đối chiếu và phục hồi nếu cần | Codex |
| R3 | Server/LAN lỗi | 3 | 5 | 15 | Health fail, timeout | IP/hostname ổn định, backup, quy trình khởi động; giữ nháp, không post offline | Chủ dự án/Codex |
| R4 | Backup không phục hồi được | 2 | 5 | 10 | Backup lỗi, restore fail | Backup tách thiết bị, kiểm tra restore; phục hồi bản hợp lệ, xử lý độ lệch bằng quy trình | Chủ dự án/Codex |
| R5 | Thiếu trải nghiệm kiểm thử Windows | 4 | 4 | 16 | Test UI/print/LAN chưa chạy | Chạy sớm ở G1, log chưa kiểm; kiểm thử thật trước đưa vào sử dụng | Chủ dự án |
| R6 | Phạm vi đa ngành mở rộng quá sớm | 4 | 3 | 12 | Thêm tính năng chưa có test | Baseline 21 FR, backlog mới; re-plan nếu nhu cầu cấp thiết | Chủ dự án |
| R7 | Dữ liệu cũ chưa biết | 3 | 4 | 12 | Import lỗi, số dư lệch | Preview/mapping, snapshot số dư; giữ dữ liệu nguồn, khảo sát lịch sử sau | Chủ dự án/Codex |
| R8 | Truy cập trái quyền/mất dữ liệu nhạy cảm | 2 | 5 | 10 | Endpoint trả giá vốn/PII sai vai trò | HTTPS, quyền server, secret/backup bảo vệ; khóa phiên, điều tra và khắc phục | Codex/chủ dự án |
| R9 | Nghĩa vụ chứng từ thực tế chưa rõ | 3 | 5 | 15 | Cần phát hành hóa đơn điện tử hoặc báo cáo thuế | Xác minh với chuyên gia phù hợp nếu phát sinh; phạm vi MVP chứng từ nội bộ | Chủ dự án |

R4, R8 là rủi ro ít khả năng theo giả định nhưng hậu quả nghiêm trọng; vẫn cần kiểm soát. Điểm số không phải xác suất thành công.

## 5. Tiêu chí dừng / điều chỉnh và chuyển phạm vi

HOLD ghi dữ liệu thật khi sai lệch tiền/kho/nợ, lỗi phân quyền nghiêm trọng, restore chưa chứng minh, không có server/LAN phù hợp hoặc nghĩa vụ nghiệp vụ bắt buộc chưa đáp ứng. Tiếp tục dev độc lập, sửa nguyên nhân, chạy lại kiểm thử. PILOT đạt nếu tất cả FR MVP, NFR quan trọng và ca TEST_PLAN bắt buộc đạt, đối chiếu 0 sai lệch và không lỗi nghiêm trọng mở. REVISE nếu tốc độ, usability hoặc mô hình kinh doanh cần đổi; ghi lại bằng chứng. GO cho nội bộ sau pilot và chủ dự án nghiệm thu; không đồng nghĩa sẵn sàng thương mại.

## 6. Lộ trình sau MVP

- V1.1 chuyển kho, hạn nợ, thông báo, danh mục diễn giải/chi phí, khóa/mở sổ.
- V1.2 lô/hạn dùng, serial/bảo hành, màu/kích cỡ, quy tắc đặc thù từng ngành sau khi khảo sát.
- V1.3 kế hoạch và báo cáo nâng cao; xem xét chuyển sổ và cấu hình vị trí dữ liệu an toàn, không xóa lịch sử. Xuất dữ liệu và chuyển đổi lịch sử nếu xác định được nguồn.
- V2.0 nhiều chi nhánh, truy cập từ xa, đồng bộ offline, tích hợp hóa đơn điện tử. Mỗi tính năng có yêu cầu bảo mật, nghiệp vụ và đánh giá độc lập; không cam kết triển khai trước nhu cầu.
