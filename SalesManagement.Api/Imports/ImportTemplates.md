# Mẫu CSV danh mục v1

Các tệp mẫu dùng mã hóa UTF-8 và dấu phẩy ngăn cách cột. Dòng đầu chứa tên cột và dòng thứ hai chỉ là dữ liệu giả để minh họa. Thay hoặc xóa dòng minh họa trước khi nhập.

Mã và tên là bắt buộc. Mã được xử lý như văn bản, gồm cả số 0 ở đầu, và không được trùng trong cửa hàng. Tệp Excel phải lưu cột mã ở định dạng văn bản. Mã nhóm, hàng và đơn vị phải tham chiếu danh mục đang hoạt động. Barcode nếu cung cấp phải duy nhất.

Số thập phân dùng dấu chấm, không dùng dấu phân cách hàng nghìn, tối đa sáu chữ số thập phân. Hệ số quy đổi phải lớn hơn 0. Trường true/false nhận `true` hoặc `false`. `method` nhận 1 cho tiền mặt hoặc 2 cho chuyển khoản. Sản phẩm có một dòng đơn vị cơ sở trong tệp products. Các đơn vị phụ nằm trong tệp product-units, với hệ số tính theo đơn vị cơ sở.

| Loại | Cột bắt buộc | Cột tùy chọn |
|---|---|---|
| units | code, name | |
| product-groups | code, name | parentCode |
| partner-groups | code, name | |
| products | code, name, baseUnitCode, defaultSalePrice, minStockBase | groupCode, type, barcode |
| product-units | productCode, unitCode, factorToBase | barcode |
| partners | code, fullName, isCustomer, isSupplier | shortName, phone, address, region, groupCode |
| warehouses | code, name, isDefault | |
| cash-accounts | code, name, method | |
