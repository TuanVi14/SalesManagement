# Đặc tả yêu cầu phần mềm (SRS)

ID SM-SRS | v0.1.0 | 17/12/2026 | Baseline đề xuất

## 1. Mục tiêu và phạm vi

Cửa hàng nhỏ đa ngành quản lý hàng hóa, mua/bán, kho, công nợ, thu chi, doanh thu và an toàn dữ liệu bằng nhiều máy Windows nối LAN. Chủ cửa hàng theo dõi tập trung, nhân viên thao tác theo quyền. Dữ liệu giao dịch lưu trên server nội bộ. Không phụ thuộc Internet cho nghiệp vụ cốt lõi; khi mất LAN/server chỉ cho lưu nháp cục bộ không nhạy cảm hoặc giữ nháp trong bộ nhớ, không tạo chứng từ chính thức.

Ảnh tham chiếu xác nhận menu chứng từ, danh mục/số dư, công nợ/tiền mặt, báo cáo kho và hệ thống. Ảnh cho thấy trường ngày, số, khách/nhà cung cấp, địa chỉ, kho, sản phẩm, đơn vị, số sỉ/lẻ, đơn giá, khuyến mãi, chiết khấu, ghi chú, thời hạn nợ, nợ cũ, thanh toán và nợ còn lại; có lọc theo kỳ/kho/đối tác/mặt hàng, xem in. Cơ chế giá vốn, làm tròn, số lượng quy đổi và chênh lệch thành tiền trong một số ảnh chưa kiểm chứng. Không nhập dữ liệu cá nhân thật từ ảnh.

## 2. Đối tượng và điều kiện

- Chủ cửa hàng/admin quản lý cấu hình, giá, quyền, chứng từ, số dư, báo cáo và phục hồi.
- Nhân viên bán hàng (cashier) tạo/lưu bán hàng, thu tiền được phép, xem hàng tồn và đối tác phục vụ giao dịch; hạn chế giá vốn, tổng công nợ và lợi nhuận.
- Nhân viên kho (warehouse) nhập hàng, trả hàng mua, xem kho; điều chỉnh cần admin phê duyệt; không xem lợi nhuận.
- Quyền chi tiết trong ARCHITECTURE.md; mặc định từ chối khi chưa cấp.
- Một cửa hàng, nhiều máy; nhiều danh mục kho nhưng MVP không có nghiệp vụ chuyển kho. Ba vai trò; số người dùng và lưu lượng đang giả định theo README. Mã vạch dùng như trường nhận dạng và máy quét dạng bàn phím, không yêu cầu tích hợp thiết bị riêng.

## 3. Yêu cầu chức năng (FR)

Mọi thao tác ghi phải có xác thực, kiểm tra quyền, validate server, audit đối với thay đổi quan trọng, thông báo lỗi và không ghi một phần. IDs dùng xuyên suốt tài liệu.

| ID | Yêu cầu và tiêu chí chấp nhận |
|---|---|
| FR-01 | Đăng nhập, đăng xuất, đổi mật khẩu, admin tạo/vô hiệu tài khoản/gán vai trò. API chặn quyền thiếu, đăng nhập sai báo chung, người vô hiệu không thao tác tiếp. |
| FR-02 | Danh mục sản phẩm: mã duy nhất, tên, nhóm/loại, đơn vị cơ sở, đơn vị phụ với hệ số, barcode nếu có, giá bán mặc định, ngưỡng tồn, trạng thái. Tìm theo mã/tên/barcode; sản phẩm có phát sinh chỉ ngừng sử dụng. |
| FR-03 | Danh mục đối tác với mã, tên, tên tắt, điện thoại, địa chỉ, khu vực, nhóm, vai trò khách/nhà cung cấp/cả hai. Tìm/lọc, không xóa lịch sử đối tác có giao dịch. |
| FR-04 | Danh mục kho, số dư tồn đầu kỳ gồm số lượng và giá trị, công nợ đầu kỳ theo chiều và đối tác, số dư quỹ theo phương thức. Admin duyệt import rồi ghi sổ nguyên tử; nhập trùng bị phát hiện; không sửa số dư trực tiếp. |
| FR-05 | Bán hàng: chứng từ số/ngày, kho mỗi dòng, đối tác hoặc khách lẻ, phương thức, sản phẩm/đơn vị/SL/giá, chiết khấu tổng, cờ khuyến mại, ghi chú, hạn nợ, thanh toán; xem tồn. Server tính lại số tiền và ngăn tồn âm, ghi doanh thu, kho, AR, tiền, cùng giao dịch; xem mã chứng từ đã ghi. |
| FR-06 | Mua hàng: đối tác bắt buộc, hàng/kho/SL/giá, chiết khấu, hạn nợ/thanh toán; ghi hàng vào kho và AP/tiền đồng thời, cập nhật giá mua gần nhất. |
| FR-07 | Hàng bán trả lại: chọn hóa đơn/dòng gốc, lượng trả còn hợp lệ; nhập lại giá vốn gốc và giảm doanh thu/AR hoặc hoàn tiền theo quy tắc. |
| FR-08 | Xuất trả nhà cung cấp: chứng từ gốc, lượng trả hợp lệ và đủ tồn; giảm AP/nhận tiền, giảm tồn theo giá vốn hiện hành; ghi chênh lệch giá trị nếu có. |
| FR-09 | Quản lý chứng từ: danh sách/chi tiết, nháp sửa được, ghi sổ, hủy theo quyền và điều kiện, tra cứu số/ngày/đối tác/kho/trạng thái, xem in và in chứng từ nội bộ. Không xóa chứng từ đã ghi. |
| FR-10 | Phiếu thu/chi: số/ngày, đối tác tùy loại, diễn giải, phương thức, số tiền, ghi chú, phân bổ vào công nợ hoặc lý do thu/chi khác, xem số dư còn lại và in. Không ghi trùng thanh toán. |
| FR-11 | Sổ chi tiết/tổng hợp phải thu, phải trả, theo đối tác và chứng từ; số dư đầu/phát sinh tăng giảm/số dư cuối theo kỳ; mở chi tiết chứng từ. |
| FR-12 | Sổ thu chi theo phương thức và kỳ, số dư đầu kỳ, thu, chi, cuối kỳ; lọc lý do/đối tác; đối chiếu với thanh toán và phiếu. |
| FR-13 | Kiểm kê/điều chỉnh kho: lưu số đếm, lý do, chênh lệch, admin duyệt; kiểm tra số dư ngay lúc ghi, cảnh báo nếu đã thay đổi từ lúc kiểm kê; ghi movement và audit. |
| FR-14 | Nhập xuất tồn theo kỳ, kho, nhóm/mặt hàng: tồn đầu, nhập, xuất, tồn cuối cả lượng và giá trị; sổ chi tiết từng hàng/kho và tồn tại ngày cuối kỳ. Cảnh báo tồn thấp. |
| FR-15 | Bảng kê hóa đơn bán/mua theo thời gian, khách/nhà cung cấp, mặt hàng/nhóm/kho; chi tiết dòng và tổng theo chứng từ. Báo cáo doanh thu thuần, giá vốn, lợi nhuận gộp; tách trả hàng. Lọc riêng chi phí khác và không đồng nhất dòng tiền với lợi nhuận. |
| FR-16 | Bộ lọc báo cáo thống nhất: ngày tùy chọn, tháng, quý, năm, từ tháng–đến tháng; chọn tất cả/một/nhiều đối tác/hàng, khu vực, nhóm, nhà cung cấp (theo giao dịch nếu cần). Xem trước và in, có tổng và kỳ. |
| FR-17 | Thông tin cửa hàng, địa chỉ, điện thoại, VND, máy in, kho mặc định, cấu hình máy khách URL API. Thiết lập không cần dữ liệu thương hiệu mẫu. |
| FR-18 | Sao lưu tự động hàng ngày, sao lưu thủ công, danh sách và xác minh backup, hướng dẫn phục hồi trên DB thử rồi DB thật khi cho phép. Nhật ký lỗi backup và cảnh báo admin. |
| FR-19 | Audit ghi người, thời gian, hành động, đối tượng, lý do, correlation ID; không log mật khẩu/token. Kiểm tra đối chiếu kho, công nợ, quỹ với sổ phát sinh; hiển thị sai lệch, không âm thầm sửa. |
| FR-20 | Nhập CSV/Excel danh mục và số dư đầu kỳ: mẫu cột, xem trước, validate, lỗi theo dòng, phát hiện trùng, xác nhận, commit nguyên tử, báo cáo kết quả. Không nhập lịch sử nguồn cũ chưa biết. |
| FR-21 | Trang tổng quan ngày/kỳ có doanh thu thuần, số giao dịch, phải thu, phải trả, hàng sắp hết; tất cả lấy từ dữ liệu server và theo quyền. |

## 4. Bản đồ 48 mục chức năng từ ảnh

Các dòng dưới là 48 mục menu nhận diện (9+9+10+12+8), có thể hợp nhất thành màn hình/báo cáo chung. Không coi mỗi mục là một module riêng. “Phần” nghĩa MVP làm nghiệp vụ chính, phần đầy đủ hoãn theo ROADMAP.

| # | Nhóm / mục tham chiếu | MVP / dự kiến |
|---:|---|---|
| 01 | Chứng từ — Hóa đơn bán hàng | FR-05 |
| 02 | Hóa đơn mua hàng | FR-06 |
| 03 | Nhập hàng trả lại | FR-07 |
| 04 | Xuất trả hàng mua | FR-08 |
| 05 | Hóa đơn bán lẻ | FR-05 |
| 06 | Phiếu thu tiền mặt | FR-10 |
| 07 | Phiếu chi tiền mặt | FR-10 |
| 08 | Chuyển kho nội bộ | V1.1 |
| 09 | Đăng ký kế hoạch | V1.3 |
| 10 | Danh mục — Danh mục khách hàng | FR-03 |
| 11 | Danh mục hàng hóa | FR-02 |
| 12 | Danh mục kho | FR-04 |
| 13 | Nợ phải trả ban đầu | FR-04/20 |
| 14 | Nợ phải thu ban đầu | FR-04/20 |
| 15 | Tồn kho ban đầu | FR-04/20 |
| 16 | Danh mục kế hoạch | V1.3 |
| 17 | Danh mục diễn giải | FR-10: lý do cơ bản; đầy đủ V1.1 |
| 18 | Thông tin doanh nghiệp | FR-17 |
| 19 | Công nợ — Tổng hợp công nợ | FR-11 |
| 20 | Chi tiết công nợ | FR-11 |
| 21 | Công nợ đến hạn | V1.1 (MVP lưu hạn nợ) |
| 22 | Công nợ quá hạn | V1.1 |
| 23 | Bảng thông báo công nợ | V1.1 |
| 24 | Sổ thu chi tiền mặt | FR-12 |
| 25 | Sổ tập hợp chi phí | FR-10/12 cơ bản; V1.1 báo cáo phân nhóm |
| 26 | Doanh số khách hàng | FR-15 phần lọc/tổng; V1.3 bảng xếp hạng |
| 27 | Doanh số hàng hóa | FR-15 phần lọc/tổng; V1.3 bảng xếp hạng |
| 28 | Kết quả kinh doanh | FR-15 lợi nhuận gộp; V1.3 phân tích đầy đủ |
| 29 | Báo cáo kho — Nhập xuất tồn kho | FR-14 |
| 30 | Sổ chi tiết kho | FR-14 |
| 31 | Tồn kho đầu tháng | FR-14 |
| 32 | Tồn kho cuối tháng | FR-14 |
| 33 | Bảng kê HĐ bán | FR-15 |
| 34 | Bảng kê HĐ mua | FR-15 |
| 35 | Bảng kê nhập xuất | FR-14 |
| 36 | Kết quả thực hiện kế hoạch | V1.3 |
| 37 | Sổ khách hàng | FR-03/11 lịch sử; V1.3 báo cáo chuyên sâu |
| 38 | Sổ hàng hóa | FR-02/14 lịch sử; V1.3 báo cáo chuyên sâu |
| 39 | Doanh thu bán hàng | FR-15 |
| 40 | Doanh thu khách hàng | FR-15 lọc đối tác |
| 41 | Hệ thống — Khóa sổ, mở sổ | V1.1; MVP kiểm soát thứ tự ghi sổ |
| 42 | Chuyển sổ, xóa sổ | V1.3 đánh giá lại; không xóa vật lý lịch sử |
| 43 | Lưu dự phòng | FR-18 |
| 44 | Đổi mật khẩu | FR-01 |
| 45 | Danh sách người sử dụng | FR-01 |
| 46 | Kiểm tra dữ liệu | FR-19 |
| 47 | Đổi vị trí lưu dữ liệu | V1.3 cấu hình server có kiểm soát |
| 48 | Cài đặt tùy chọn | FR-17 |

## 5. Yêu cầu phi chức năng (NFR)

| ID | Yêu cầu | Tiêu chí mục tiêu |
|---|---|---|
| NFR-01 | Nhất quán giao dịch, đồng thời | Không tồn âm, không duplicate, không ghi một phần; đối chiếu ledger = projection; TST-08–13 |
| NFR-02 | Hiệu suất trên LAN | p95 tìm hàng <= 1s, lưu giao dịch 5 dòng <= 2s, báo cáo tháng <= 5s với tải thử README sau warmup; đo trên cấu hình được ghi rõ |
| NFR-03 | An toàn truy cập | HTTPS tin cậy nội bộ, authorization server, tài khoản DB giới hạn, không lộ secrets; TST-15–16 |
| NFR-04 | Phục hồi | Backup mỗi ngày, mục tiêu RPO <= 24h, RTO <= 4h trong kịch bản đã thử; kiểm thử restore/đối chiếu |
| NFR-05 | Dễ dùng | Tiếng Việt, thao tác keyboard, cửa sổ WinForms thay đổi kích thước và bố cục thích ứng vùng làm việc khả dụng, DPI Windows; 1366×768 là môi trường tham chiếu tương thích, giao dịch 5 mặt hàng <=60s đối với người được hướng dẫn, có lỗi dễ hiểu |
| NFR-06 | Khả năng triển khai | Server tự khởi động dịch vụ, client cấu hình URL, hoạt động mất Internet; mất LAN báo trạng thái, lưu nháp không ghi sổ |
| NFR-07 | Bảo trì | Migration versioned, log có correlation ID, API hợp đồng versioned; test tự động, hướng dẫn cập nhật/rollback |
| NFR-08 | Bảo mật dữ liệu | Hạn chế truy cập backup, PII, log và bản in; chỉ lưu thông tin cần thiết; dùng dữ liệu tổng hợp giả lập trong test |

## 6. Ngoài phạm vi và điều kiện nghiệm thu

Chưa xây multi-branch, bán trực tuyến, đồng bộ offline giữa các máy, lô/hạn dùng/serial/biến thể, kế hoạch nâng cao, kế toán thuế hoặc phát hành hóa đơn điện tử. Chức năng hủy/đảo xử lý theo quy tắc, không xóa lịch sử. Tất cả FR/NFR MVP phải có trace đến TEST_PLAN và TASKS; mốc G5 trong ROADMAP. Nếu chi tiết dữ liệu cũ, quy đổi đặc thù, máy in, thiết bị hoặc yêu cầu pháp lý thay đổi, cập nhật SRS và đánh giá tác động trước mở rộng.
