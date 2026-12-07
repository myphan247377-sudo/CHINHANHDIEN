---
name: wpf-desktop
description: Xây dựng giao diện React 19/TypeScript/Tailwind CSS nhúng trong WPF WebView2, kết nối ASP.NET Core Web API (/api/v1) + SignalR và SQL Server.
---

Thiết kế và phát triển lớp giao diện & kết nối cho **Electricity bill ProMax** trên nền tảng **WPF + WebView2 (React 19 + TypeScript + Tailwind CSS v4) + ASP.NET Core Web API (`/api/v1`) + SignalR + Microsoft SQL Server (EF Core 10)**:

1. **Tách lớp & chế độ kép:** Giữ `DienChiNhanh.Core` độc lập hoàn toàn với EF Core, ASP.NET Core và WPF. Hỗ trợ đồng thời 2 chế độ kết nối trên Desktop (`DirectSql` trực tiếp SQL Server và `ApiServer` qua `BranchApiClient` + JWT + SignalR `/hubs/branch`), cùng kiểm soát xung đột đồng thời `RowVersion` (`HTTP 409 Conflict`).
2. **Nhận diện UI/UX chuẩn ngành điện:** Hỗ trợ bộ màu nhận diện EVN (`#0B3D91` xanh đậm, `#D97706` vàng cam cảnh báo, `#0F766E` xanh ngọc đã thu/hợp lệ, `#B91C1C` đỏ nợ quá hạn/cắt điện), giữ tương thích các theme tùy chỉnh sẵn có, định dạng số/tiền tệ `vi-VN` (`tabular-nums`), điều hướng bàn phím và chống nhấn đúp khi `IsBusy = true`.
3. **Phân quyền 6 vai trò RBAC trên cả UI và API/Bridge:** Tự động ẩn/khóa chức năng theo vai trò (`Customer`, `MeterReader`, `BillingClerk`, `Cashier`, `BranchDirector`, `Admin`), kiểm tra dữ liệu và quyền hạn ở cả Service/API kể cả khi bỏ qua validation trên giao diện.
4. **Các màn hình trọng tâm cần bảo đảm:** Dashboard 12 tháng + 4 thẻ KPI + cảnh báo ưu tiên (`±30%`, quá hạn `>15` ngày, hết hạn kiểm định `<30` ngày, đổi công tơ); Quản lý KH & HĐMBĐ (CCCD/MST, TBA/Tuyến, số hộ, đa mục đích `100%`); Ghi chỉ số (hỗ trợ 3 giá `BT/CĐ/TĐ`, quay vòng, ảnh OCR, đồng bộ đo xa AMR, tab Phúc tra bất thường); Biểu giá động + mô phỏng tính thử 5 hồ sơ; Phát hành HĐĐT (tách Tính nháp / Ký số CQT, điều chỉnh/thay thế, VietQR + Webhook, đối soát sao kê); Nhắc nợ & Lệnh cắt/đóng điện; Báo cáo doanh thu – thuế GTGT – tuổi nợ; Quản trị & Audit Log; Trợ lý AI Insights; và Cổng tra cứu khách hàng `/portal`.
5. **Bản in HĐĐT A4 (`InvoicePrintPreviewWindow`):** Dựng `FlowDocument` khổ A4 chuẩn NĐ `123/2020/NĐ-CP` (mẫu số/ký hiệu `1C26TĐL`, số HĐ 8 chữ số, mã CQT 32 ký tự, bảng kê chi tiết 5 bậc/3 giá, VAT 8%, số tiền bằng chữ, khung Chữ ký số hợp lệ và mã VietQR).
