namespace SalesManagement.Desktop.Forms.Import;

internal static class BatchErrors
{
    internal static string Translate(string code) => code switch
    {
        "required" => "Trường này bắt buộc.",
        "too_long" or "value_too_long" => "Giá trị vượt độ dài cho phép.",
        "duplicate_code" => "Mã đã được sử dụng.",
        "duplicate_barcode" => "Barcode đã được sử dụng.",
        "duplicate_unit" => "Đơn vị đã có trên hàng hóa.",
        "invalid_file" => "Tệp sai định dạng, vượt giới hạn hoặc chứa nội dung không được hỗ trợ.",
        "invalid_columns" => "Tiêu đề cột không khớp mẫu của loại dữ liệu đã chọn.",
        "invalid_boolean" => "Giá trị phải là true hoặc false.",
        "invalid_decimal" => "Số hoặc độ chính xác không hợp lệ.",
        "invalid_product" => "Hàng hóa không tồn tại hoặc đã ngừng sử dụng.",
        "invalid_unit" or "invalid_product_unit" => "Đơn vị không hợp lệ hoặc đã ngừng sử dụng.",
        "invalid_group" => "Nhóm không tồn tại hoặc đã ngừng sử dụng.",
        "invalid_method" => "Chọn 1 (tiền mặt) hoặc 2 (chuyển khoản).",
        "role_required" or "invalid_partner_for_debt_direction" => "Kiểm tra vai trò khách hàng hoặc nhà cung cấp.",
        "invalid_warehouse" => "Kho không tồn tại hoặc đã ngừng sử dụng.",
        "invalid_cash_account" => "Quỹ không tồn tại hoặc đã ngừng sử dụng.",
        "invalid_quantity" or "invalid_base_quantity" => "Số lượng hoặc kết quả quy đổi không hợp lệ.",
        "invalid_vnd_amount" => "Nhập số tiền hợp lệ bằng đồng nguyên.",
        "duplicate_opening_stock" or "duplicate_opening_cash" or "duplicate_opening_source" => "Dòng đầu kỳ bị trùng.",
        "opening_stock_already_in_use" or "opening_debt_already_in_use" or "opening_cash_already_in_use" =>
            "Đối tượng đã có số dư đầu kỳ hoặc phát sinh nghiệp vụ.",
        "opening_due_date_before_business_date" => "Hạn thanh toán đứng trước ngày đầu kỳ.",
        "zero_quantity_requires_zero_value" => "Số lượng bằng 0 phải có giá trị bằng 0.",
        "opening_stock_cost_out_of_range" => "Giá vốn đầu kỳ vượt độ chính xác cho phép.",
        "invalid_business_date" or "invalid_date" => "Ngày không hợp lệ.",
        "invalid_kind" => "Loại dữ liệu không khớp mẫu.",
        "not_found" => "Mã không tìm thấy trong danh mục.",
        "not_validated" => "Chưa kiểm tra nghiệp vụ. Hãy xử lý lỗi định dạng của tệp.",
        "invalid_opening_line_count" => "Số dòng đầu kỳ vượt giới hạn cho phép.",
        "opening_preview_stale" or "import_validation_changed" => "Dữ liệu đã thay đổi. Hãy kiểm tra và xem trước lại.",
        "opening_batch_not_draft" or "import_already_committed" => "Lô đã thay đổi trạng thái. Hãy tra cứu kết quả.",
        _ => $"Dữ liệu không hợp lệ ({code})."
    };
}
