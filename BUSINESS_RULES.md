# Quy tắc nghiệp vụ

SM-BR | v0.1.0 | 17/12/2026 | Mặc định đề xuất, cần đối chiếu với cửa hàng

Ảnh chỉ xác nhận các trường và báo cáo. Không thể suy ra chính xác thuật toán giá vốn/đổi đơn vị/chiết khấu từ ảnh. Chính sách dưới đây là baseline cho MVP, mọi thay đổi phải cập nhật test và dữ liệu, không áp dụng hồi tố một cách âm thầm. Số ví dụ là dữ liệu giả lập.

## BR-01. Số, đơn vị, làm tròn

- VND, decimal; số lượng và hệ số tối đa 6 chữ số thập phân; đơn giá tối đa 6 chữ số thập phân. Chấp nhận lượng nhập >0, hệ số>0, đơn giá>=0. Mức precision thấp hơn nếu cửa hàng muốn cấu hình sau.
- SL cơ sở = round6(SL nhập × hệ số đơn vị). Từ chối nếu kết quả 0 hoặc yêu cầu độ chính xác cao hơn khả năng lưu. Ví dụ 2 thùng × 12 + 3 chai = 27 chai; biểu mẫu có thể nhập hai dòng cùng hàng với đơn vị khác nhau; tổng xuất theo kho/sản phẩm.
- Đơn giá theo đơn vị nhập, không nhân hệ số lần hai khi tính tiền. Đơn giá hiển thị nhập/sỉ/lẻ rõ đơn vị. Lưu snapshot hệ số và đơn vị trên dòng giao dịch.
- Gross dòng = roundVND(SL nhập × đơn giá) với midpoint away from zero; tiền nguyên đồng. Nếu khuyến mại miễn phí thì đơn giá 0 và đánh dấu, vẫn xuất/nhập kho với giá vốn phù hợp. Không để hàng bán giá 0 ngoài quyền/chính sách.
- Chiết khấu chứng từ = nhập số tiền hoặc % (0..100), không áp dụng hai loại cùng lúc; roundVND(subtotal × %/100). Phân bổ theo tỷ lệ gross dòng; dùng phần nguyên và phương pháp phần dư lớn nhất, hòa thì LineNo nhỏ trước, đảm bảo tổng phân bổ đúng discount và không vượt gross mỗi dòng. Net = gross - allocation; total = tổng net.
- Ví dụ gross 100.000 + 200.000 = 300.000, CK 10%=30.000, net lần lượt 90.000 và 180.000. Số lưu server là chuẩn; UI preview chỉ dự kiến.

## BR-02. Trạng thái, số và ngày

- Draft -> Posted hoặc Cancelled (chỉ nháp). Posted -> Voided chỉ bằng hành động hủy có quyền/lý do, ghi reversal, không sửa/xóa số/dòng gốc. Trả hàng là chứng từ độc lập liên kết gốc, không làm gốc mất trạng thái Posted.
- Server cấp số khi post: BH/MH/TBH/TMH/PT/PC/KK/SD + năm + counter (ví dụ BH-2026-000001). Counter theo loại/năm, bảo đảm unique; chấp nhận có khoảng trống, không tự tái sử dụng số.
- DueDate không trước ngày chứng từ; ngày kinh doanh tính theo Việt Nam, thời điểm post UTC do server. Không cho ngày tương lai của chứng từ đã ghi. MVP không ghi lùi trước ngày nghiệp vụ gần nhất đã ghi của từng kho/sản phẩm hoặc khoản công nợ/quỹ bị tác động, để giữ giá vốn và dòng thời gian nhất quán. Có thể ghi trong cùng ngày theo thứ tự post/ID. Admin dùng điều chỉnh hiện tại khi sai; khóa/mở sổ hoàn chỉnh V1.1.
- Voided vẫn xuất hiện trong lịch sử. Báo cáo theo as-of date tính gốc và reversal đúng ngày, không biến mất lịch sử kỳ cũ.

## BR-03. Mở đầu kỳ và import

- Thiết lập store, kho, đối tác, hàng, đơn vị, quỹ. Import danh mục bằng mã ổn định; mỗi dòng có loại, khóa, số lượng/giá trị, nguồn tham chiếu. Preview báo lỗi (trùng mã, đơn vị không biết, số âm, thiếu đối tác); commit atomic và dùng idempotency key.
- Admin chốt đúng ngày mở sổ trước nghiệp vụ phát sinh cho từng thực thể liên quan. Tồn đầu phải có quantity>=0, value>=0; quantity=0 thì value=0. Tạo stock movement, debt item+movement hoặc cash movement; tổng giá trị đối chiếu sổ nguồn. Không nhập đè khi đã có giao dịch, dùng adjustment hoặc quy trình migration riêng.
- File Excel an toàn chỉ đọc ô dữ liệu, không chạy macro; từ chối định dạng không hỗ trợ. CSV UTF-8; parsing ngày/decimal có quy ước rõ. Nếu chuyển dữ liệu WESTSOFT, khảo sát export/schema, mapping, trùng, đơn vị, đối chiếu trên DB thử; chưa cam kết nhập lịch sử.

## BR-04. Nhập hàng và giá vốn

- Nhà cung cấp bắt buộc, kho/sản phẩm hợp lệ, đơn vị active, quantity>0, giá>=0. Tổng net mua ghi giá trị nhập kho; chi phí khác ngoài hóa đơn ghi riêng trong MVP; không cộng tùy tiện vào giá vốn.
- Bình quân gia quyền liên hoàn: Q mới = Q cũ + Q nhập; V mới = V cũ + net mua; giá bình quân = V mới / Q mới (nếu Q mới>0). Lưu lượng và giá trị sổ; giá bình quân hiển thị làm tròn, giá trị ghi sổ dùng phép chia decimal đầy đủ. LastPurchasePrice lưu theo đơn vị cơ sở giá thực tế net/SL cơ sở sau post; bản in ghi snapshot giá nhập theo đơn vị giao dịch.
- Ví dụ tồn 10 × 40.000 = 400.000; nhập 10 × 50.000 = 500.000 => Q=20,V=900.000, giá vốn bình quân 45.000.
- Mua trả ngay: cash out Paid; phần chưa trả tạo AP. Nhà cung cấp có nhiều khoản theo chứng từ, không gộp mất dấu khoản.

## BR-05. Xuất bán, tính giá vốn

- Kiểm tra tồn từng khóa kho/sản phẩm trong transaction, cộng lượng yêu cầu của mọi dòng trùng. Không tồn âm. Nếu đủ: costTotal = roundVND(V/Q × Q xuất), khi xuất hết Q thì costTotal=V để không còn giá trị rác. Phân bổ chi phí theo lượng các dòng của cùng khóa (phần dư lớn nhất), lưu cost snapshot. V mới = V - costTotal.
- Ví dụ sau BR-04 bán 4 với giá 60.000 => doanh thu 240.000, giá vốn 180.000, lợi nhuận gộp 60.000, tồn 16 trị giá 720.000.
- Paid >=0 và <=total. Khách lẻ không có đối tác phải trả đủ; phần thiếu tạo AR theo chứng từ và due date tùy chọn. Số tiền khách đưa và tiền thối chỉ phục vụ UI, số tiền ghi nhận không vượt total.
- Với hàng miễn phí vẫn ghi cost và quantity. Không dùng lastPurchasePrice làm giá vốn khi ledger bình quân khác.

## BR-06. Trả hàng bán

- Chọn gốc còn hiệu lực và dòng bán; tổng lượng đã trả (sau reversal) + lượng mới <= lượng gốc. Đơn vị quy đổi theo snapshot; giá trị trả theo net gốc trên SL cơ sở, phân bổ phần dư để tổng trả hết dòng bằng net gốc. Giá vốn nhập lại theo CostAmount gốc phân bổ tương tự; không dùng giá hiện hành. Lượng nhập kho đủ điều kiện bán; hàng hỏng xử lý điều chỉnh riêng.
- Chủ dự án xác nhận làm tròn từng lần theo BR-01. Trước lần trả hết, lấy tỷ lệ lượng cơ sở trên dòng gốc, làm tròn và giới hạn bằng số tiền còn lại của dòng. Lần trả hết lấy toàn bộ phần còn lại. Áp dụng cho net, phần chiết khấu đã phân bổ và giá vốn bán lịch sử. Ví dụ net 100 đ, trả từng đơn vị trong ba đơn vị thì nhận 33 đ, 33 đ và 34 đ.
- Giảm AR của gốc tối đa khoản còn nợ; phần dư hoàn tiền theo phương thức và quyền (nếu đủ quỹ), không tạo khoản nợ âm. Nếu refund không thể ngay, giữ nháp và báo admin; khoản có dư trả sau là ngoài MVP. Hoàn tiền qua Payment + CashMovement trong cùng transaction.
- Ghi sổ trả bán cần `SaleReturnPost`. Nếu phát sinh chi hoàn tiền, cần thêm `CashExpensePost` và người ghi sổ xác nhận số tiền thực chi.
- Ví dụ bán 240.000, còn AR 60.000, trả hàng 120.000 => giảm AR 60.000, hoàn tiền 60.000; nhập lại giá vốn gốc tương ứng.
- Giá trị giảm doanh thu và hoàn giá vốn ghi ngày trả; tổng báo cáo không sửa doanh thu gốc ngày trước.

## BR-07. Trả hàng mua

- Chọn chứng từ/dòng đã mua, tổng trả <= lượng gốc còn được trả; đủ tồn hiện tại. Giá trị đối trừ nhà cung cấp theo net mua gốc, dùng phân bổ phần dư như BR-06. Xuất kho theo bình quân hiện hành (quy tắc BR-05). Chênh lệch giá trị đối trừ và cost xuất ghi riêng thành chênh lệch trả hàng mua trong báo cáo quản trị; không gọi là doanh thu bán.
- Giảm AP gốc, dư thì nhận hoàn tiền từ nhà cung cấp theo phương thức; chỉ ghi post khi giao dịch đối trừ/hoàn tiền thật được xác nhận. Không tự tạo AP âm.
- Ghi sổ trả mua cần `PurchaseReturnPost`. Nếu phát sinh tiền nhận lại, cần thêm `CashReceiptPost` và người ghi sổ xác nhận số tiền thực nhận.
- Ví dụ trả 2 đơn vị giá mua gốc 50.000, vốn hiện hành 45.000 => giảm AP/thu 100.000, giảm tồn 90.000, chênh lệch +10.000; không tăng doanh thu bán.

## BR-08. Công nợ

- AR phải thu, AP phải trả, giá trị dương. Một đối tác có thể ở cả hai chiều; hiển thị tách, không tự bù trừ. Outstanding = tổng phát sinh tăng - giảm theo khoản; tổng đối tác = sum khoản mở.
- Số nợ cũ UI là snapshot tại thời điểm đọc; post lấy lại giá trị. Nợ mới = nợ cũ + phần chưa thanh toán hoặc giảm theo khoản; trường “còn lại” phân biệt dư của hóa đơn và tổng nợ đối tác.
- Phiếu thu SettleAR / phiếu chi SettleAP phân bổ vào khoản người dùng chọn, mặc định gợi ý FIFO ngày phát sinh/ID; server kiểm tra tổng allocation=amount và không vượt dư từng khoản dưới lock. Không áp dụng trả trước/hạch toán dư âm trong MVP. Nếu số tiền vượt dư, báo lỗi và cho chỉnh.
- Hạn nợ lưu từ đầu, có thể rỗng. Báo cáo đến hạn/quá hạn đầy đủ V1.1; ngày quá hạn nếu unpaid>0 và dueDate<ngày báo cáo (dueDate ngày báo cáo là đến hạn).

## BR-09. Kiểm kê và điều chỉnh

- Nháp ghi lượng sổ/version lúc kiểm, lượng thực đếm và lý do. Admin khi post kiểm tra projection/version vẫn đúng; nếu khác trả conflict, yêu cầu đối chiếu lại.
- Delta = counted - current. Delta<0 xuất theo BR-05, delta>0 nhập theo bình quân hiện tại nếu có tồn; khi Q=0, admin cung cấp giá điều chỉnh có căn cứ. Không sinh hóa đơn hoặc công nợ. Delta=0 không tạo movement, vẫn lưu kết quả kiểm kê. Giá trị chênh lệch được báo riêng.
- Không âm kho. Không đổi đơn vị cơ sở hoặc hệ số đã sử dụng một cách hồi tố. Muốn đổi quy đổi cho giao dịch mới phải giữ snapshot lịch sử và kiểm tra ảnh hưởng.

## BR-10. Tiền và thu chi

- Mỗi khoản thu/chi tác động đúng một CashAccount (tiền mặt/chuyển khoản), amount>0. Thanh toán gắn hóa đơn qua payment source; phiếu thu/chi riêng không ghi lại khoản đã thanh toán. Thu/chi khác có diễn giải và quyền; không tự đổi doanh thu hoặc tồn. Phiếu thu công nợ không phải doanh thu mới.
- Số dư cuối = số dư đầu + thu - chi. Mặc định MVP không ghi chi vượt số dư tài khoản (kể cả hoàn tiền), cần mở đầu kỳ đúng và kiểm chứng với cách cửa hàng quản lý tiền mặt/ngân hàng; không cho âm để che thiếu dữ liệu.
- Chuyển tiền giữa quỹ/ngân hàng và đối chiếu ngân hàng tự động ngoài phạm vi MVP. Nếu cần chức năng chuyển nội bộ, thiết kế cặp movement cùng transaction trước khi sử dụng.

## BR-11. Hủy/đảo và in

- Nháp hủy không có bút toán. Chứng từ Posted admin hủy với lý do, thêm reversal liên quan ledger và cập nhật status. Chỉ hủy nếu không có trả hàng, phân bổ thanh toán hoặc nghiệp vụ downstream đang hiệu lực, ngày hợp lệ, không làm âm kho/quỹ/công nợ và không làm sai thứ tự giá vốn. Riêng hủy mua chỉ cho khi việc đảo chính xác giá trị/quantity không làm sai các giá vốn phát sinh sau (MVP yêu cầu không có movement tiếp theo cho các khóa liên quan); hủy bán nhập lại cost gốc cũng ưu tiên quy tắc không movement sau để giữ nhất quán. Nếu không đủ điều kiện dùng chứng từ trả/điều chỉnh phù hợp, không sửa lịch sử.
- Hủy thu/chi đảo allocations/movements, bảo đảm constraints. Mỗi nguồn chỉ đảo một lần. Gốc giữ nguyên số, reversal có mã liên kết, trace.
- In từ snapshot đã post; draft có nhãn “NHÁP”; lệnh in lại không tạo giao dịch. In thất bại không rollback chứng từ đã lưu, báo và cho thử in lại.

## BR-12. Báo cáo

- Kỳ ngày inclusive, tháng/quý/năm chuyển về from/to trong timezone Việt Nam; timestamp query dùng khoảng [start, endExclusive]. Số dư đầu trước from, phát sinh trong kỳ, cuối tới hết to. Không cộng tồn đầu thành nhập kỳ.
- Doanh thu thuần nội bộ = tổng net bán - net trả bán ± reversal bán; giá vốn hàng bán = cost xuất bán - cost hàng bán trả lại ± reversal bán. Lợi nhuận gộp = doanh thu thuần - giá vốn hàng bán. Không nhầm thu công nợ, thu khác hoặc mua hàng với doanh thu. Chi phí vận hành và chênh lệch kho/trả mua trình bày riêng, chưa kết luận lợi nhuận ròng kế toán.
- Báo cáo chi tiết có drill-down tới chứng từ, kỳ và tổng lọc. Nếu filter mặt hàng cắt một phần hóa đơn, ghi “tổng theo dòng lọc”; tổng hóa đơn nguyên vẹn phải hiển thị riêng nếu cần.
- Tồn, nợ, quỹ cuối kỳ khớp ledger với cùng phạm vi; số hiện tại không thay thế lịch sử. Khi chưa có nghiệp vụ/không có dữ liệu thì hiển thị 0 hoặc trạng thái rỗng rõ, không lỗi chia 0.

## BR-13. Xử lý đồng thời và mất kết nối

- Tất cả posting tính tại server. Transaction khóa kho/quỹ/khoản nợ theo thứ tự ổn định, số chứng từ và idempotency unique, check và update atomic; retry lỗi transient có giới hạn. UI không tin số dư cache để ghi sổ.
- Client phát một idempotency key cho mỗi lần xác nhận và giữ đến khi biết kết quả; retry cùng key và payload. Nếu timeout có thể đã lưu, hiện “Chưa xác định kết quả”, tra cứu server trước khi cho phép thao tác tiếp. Không tạo lại bằng key khác. Mất mạng không post offline; giữ nháp trong bộ nhớ nếu còn ứng dụng.
- Kiểm thử tình huống tồn 10, A bán 7 và B bán 5 đồng thời: một giao dịch thành công, giao dịch còn lại bị từ chối, tồn 3 hoặc 5 tùy thứ tự, không âm. Thanh toán cùng khoản nợ/quỹ cũng kiểm soát tương tự.

## BR-14. Tài khoản, audit và vận hành

Xem ARCHITECTURE.md quyền mặc định và NFR. Người dùng được cấp quyền theo vai trò, máy chủ lấy ID từ phiên đăng nhập. Mọi đổi quyền, nhập đầu kỳ, post, hủy, chỉnh giá, kiểm kê, restore được audit. Không lưu PII thừa, token hoặc password. Sự cố backup phải báo; phục hồi có kiểm thử riêng. Không chạy restore khi còn giao dịch ghi.
