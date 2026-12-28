# Hướng dẫn phát triển dành cho Codex

Phiên bản tài liệu 0.1.0 | 17/12/2026 | Trạng thái: baseline đề xuất cho MVP

## Mục tiêu và thứ tự ưu tiên

Xây dựng phần mềm quản lý bán hàng nội bộ cho cửa hàng nhỏ đa ngành, chạy trên nhiều PC Windows trong một cửa hàng qua mạng LAN. Tham chiếu 23 ảnh WESTSOFT 6.0 về nghiệp vụ. Tạo giao diện và nhận diện riêng, không tái sử dụng logo, dữ liệu khách hàng hay tài sản đồ họa của phần mềm mẫu. Ưu tiên tính chính xác, phục hồi và khả năng sử dụng.

Đọc `README.md` để bắt đầu, `TASKS.md` để chọn nhiệm vụ theo phụ thuộc, `SRS.md` để biết phạm vi, `ARCHITECTURE.md` để triển khai, `DATABASE.md` và `BUSINESS_RULES.md` để xử lý dữ liệu, `UI_SPEC.md` để xây giao diện, `TEST_PLAN.md` để nghiệm thu, `ROADMAP.md` để xác định mốc. Chỉ thị mới trực tiếp của chủ dự án được ưu tiên. Nếu tài liệu mâu thuẫn, ghi lại mâu thuẫn, giải quyết theo yêu cầu chủ dự án và quy tắc nghiệp vụ đã thống nhất rồi cập nhật các tài liệu liên quan. Các mặc định được đánh dấu đề xuất trong README có thể sửa sau khi kiểm chứng. Tiếp tục công việc độc lập ngay cả khi thông tin tùy chọn còn thiếu.

## Quy trình cho mỗi nhiệm vụ

1. Kiểm tra cây thư mục, Git status, các hướng dẫn cục bộ, mã hiện có và phụ thuộc. Bảo toàn thay đổi của người dùng.
2. Chọn nhiệm vụ chưa hoàn thành, ghi rõ ID và phạm vi, xem các tiêu chí nghiệm thu; nếu cần phân nhỏ thì đánh dấu các phần.
3. Viết mã theo từng thay đổi nhỏ, ưu tiên quy tắc nghiệp vụ và kiểm thử trước khi nối UI. Không xây lại phần đã hoạt động nếu không cần thiết.
4. Chạy restore/build/test và kiểm thử tích hợp có thể thực hiện; xem lại diff, nhật ký lỗi, tính tương thích dữ liệu. Không tuyên bố đạt khi lệnh chưa chạy hoặc môi trường không hỗ trợ.
5. Cập nhật TASKS.md (trạng thái thật, lỗi, lệnh kiểm thử và kết quả, quyết định), README khi thay đổi cách chạy; cập nhật tài liệu liên quan khi API hoặc nghiệp vụ đổi.
6. Báo cáo những gì đã làm, phần chưa kiểm chứng, cách kiểm tra tiếp trên Windows. Nếu một bước cần thiết bị Windows/máy in hoặc kết nối LAN thật, tiếp tục các kiểm thử độc lập ngoài môi trường đó.

## Công nghệ và nguyên tắc mã

- C# và .NET 10 LTS, WinForms, ASP.NET Core Web API, EF Core SQL Server, SQL Server 2025 Express (kiểm tra OS và phiên bản SDK thực tế trước cài đặt), xUnit, Git. Cập nhật bản vá tương thích.
- Tổ chức dự án Desktop, Api, Core, Infrastructure, Contracts và Tests như ARCHITECTURE.md; chia lớp theo chức năng, không cần microservice. Dùng dependency injection, kiểu dữ liệu rõ, async I/O, CancellationToken, lỗi có cấu trúc. UI gọi HTTPS API; chỉ server truy cập database.
- Không đặt logic tiền, tồn kho, công nợ hoặc phân quyền bắt buộc trong UI. Server kiểm tra dữ liệu, vai trò, giao dịch nguyên tử, tính bất biến và chống trùng lặp. Dùng decimal, UTC và ngày kinh doanh theo múi giờ Việt Nam; không dùng double cho tiền.
- Chứng từ đã ghi sổ bất biến, hủy/đảo có lý do, liên kết và kiểm tra điều kiện. Cập nhật kho/tồn/công nợ/tiền đồng thời. Không chỉnh tay số dư hoặc xóa lịch sử để che lỗi.
- Tạo migration có kiểm soát; dùng database test riêng với SQL Server thật để kiểm tra khóa, transaction và concurrency. Không thay SQLite/in-memory làm bằng chứng kiểm thử khóa SQL Server. Seed chỉ tạo dữ liệu giả lập.
- Không để mật khẩu, chuỗi kết nối, token, PII hoặc bản backup thật vào Git/log. Dùng cấu hình ngoài repo, biến môi trường hoặc secret store. Không tắt kiểm tra TLS để giải quyết lỗi kết nối. Phân quyền trên API, tài khoản DB quyền tối thiểu, xác thực mật khẩu bằng thư viện chuẩn. Kiểm tra cả đường dẫn truy cập trực tiếp và quyền cấp đối tượng.
- Dùng tên biến, lớp, lệnh và API bằng tiếng Anh nhất quán, giao diện/đặc tả tiếng Việt có dấu. Dùng Markdown UTF-8, không chứa thông tin khách hàng nhìn thấy trong ảnh mẫu.
- Không tự động xóa dữ liệu thật, thực hiện migration phá hủy, ghi đè bản sao lưu hoặc triển khai qua Internet. Khi buộc phải đổi dữ liệu thật, cần kế hoạch backup/restore, chạy thử và xác nhận phạm vi. Không đặt phụ thuộc tùy tiện để trì hoãn nhiệm vụ được phép.
- Chọn thay đổi nhỏ và có thể đảo ngược. Nếu thêm thư viện, giải thích lý do, kiểm tra tương thích/giấy phép và tránh phụ thuộc không thiết yếu.

## Tiêu chuẩn hoàn thành

Một nhiệm vụ hoàn thành khi tính năng chạy, quy tắc nghiệp vụ đúng theo tài liệu, kiểm thử thích hợp đạt, không tạo lỗi nghiêm trọng mới, và có hướng dẫn sử dụng/triển khai nếu cần. Các kiểm thử chỉ chạy được trên Windows/LAN phải ghi rõ trạng thái chưa kiểm chứng cho đến khi chạy thực tế. MVP đưa vào sử dụng sau khi đạt mốc G5 của ROADMAP.md, bao gồm thử nghiệm phục hồi và đối chiếu dữ liệu.

Không đánh dấu tùy chọn V1.1/V1.2/V1.3/V2 vào MVP nếu chưa có thay đổi phạm vi được chủ dự án thống nhất. Tài liệu là yêu cầu thiết kế, không chứng minh phần mềm đã triển khai.

## Checkpoint and Task Continuity

Duy trì `PROGRESS.md` làm hồ sơ tiến độ của nhiệm vụ hiện tại. Cập nhật liên tục sau mỗi mốc triển khai, trước thao tác quan trọng và sau mỗi lượt kiểm thử, không đợi đến cuối nhiệm vụ. Hồ sơ ghi rõ:

- Trạng thái và công việc đã hoàn thành, đang thực hiện hoặc chưa thực hiện.
- Danh sách file đã thay đổi.
- Quyết định kỹ thuật.
- Kết quả kiểm thử, checkpoint, artifacts và đường dẫn bằng chứng.
- Lỗi và blocker chưa xử lý.
- Bước tiếp theo và lệnh cần chạy.

Khi bắt đầu hoặc khôi phục phiên làm việc, đọc `PROGRESS.md` và đối chiếu với workspace thực tế. Tiếp tục từ điểm dừng, bảo toàn thay đổi hợp lệ, checkpoint và artifacts. Tránh đọc, phân tích, triển khai và kiểm thử trùng lặp đối với phần đã hoàn thành và được kiểm chứng, trừ khi có thay đổi hoặc bằng chứng cho thấy cần kiểm tra lại. Không đánh dấu DONE khi chưa đủ tiêu chí nghiệm thu và không tự ý mở rộng phạm vi nhiệm vụ.
