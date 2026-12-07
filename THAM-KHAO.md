# Tài liệu Tham khảo Pháp lý & Kỹ thuật – Electricity bill ProMax

## 1. Văn bản pháp lý & quy chuẩn ngành điện Việt Nam (Cập nhật 12/2026)

| Văn bản / Nguồn | Nội dung trọng tâm | Áp dụng vào hệ thống |
|---|---|---|
| **Luật Điện lực số 61/2024/QH15** (hiệu lực `01/02/2025`) | Khung pháp lý về HĐMBĐ, giá bán điện, đo đếm điện năng, quyền & nghĩa vụ khi ngừng/tái lập cấp điện | Quy trình ký HĐMBĐ, thông báo trước 24h & đủ 2 lần nhắc nợ trước khi cắt điện |
| **Quyết định `2892/QĐ-BCT`** (`31/10/2026`, hiệu lực `01/11/2026`) | Giá bán lẻ điện bình quân `2.159,9037 đ/kWh`; cải tiến biểu giá sinh hoạt từ 6 bậc xuống **5 bậc**; bảng giá Sản xuất, Kinh doanh, Lưu trú, Trạm sạc xe điện, HCSN | Phiên bản biểu giá hiện hành `2892/QĐ-BCT` và 5 ví dụ kiểm chứng |
| **Quyết định `1279/QĐ-BCT`** (`09/05/2025`) | Biểu giá bán lẻ điện sinh hoạt **6 bậc cũ** | Phiên bản lịch sử phục vụ ca **tách kỳ đổi giá giữa tháng** (`16/10–15/11/2026`) |
| **Quyết định `963/QĐ-BCT`** | Chuẩn hóa **03 khung giờ** (BT `06h00–17h30` & `22h30–24h00` T2–T7; CĐ `17h30–22h30` T2–T7, CN không có CĐ; TĐ `00h00–06h00`) | Bộ chỉ số 3 giá `BT / TĐ / CĐ` cho Sản xuất & Kinh doanh |
| **Nghị quyết `204/2025/QH15` & Nghị định `174/2025/NĐ-CP`** | Giảm 2% thuế suất GTGT (VAT) từ `10%` xuống **`8%`** đến hết `31/12/2026` | Tham số `ThueSuatVAT` cấu hình động theo phiên bản biểu giá (`8%` / `10%`) |
| **Nghị định `123/2020/NĐ-CP` & Thông tư `78/2021/TT-BTC`** | Quy chuẩn Hóa đơn điện tử định dạng XML, chữ ký số và mã xác thực của Cơ quan Thuế | Ký hiệu `1C26TĐL`, sinh XML hóa đơn, mã CQT 32 ký tự & mẫu A4 |
| [Cổng thông tin EVN](https://www.evn.com.vn) | Quy trình kinh doanh bán lẻ điện năng & chỉ số CMIS | Quy ước mã khách hàng `PE0100xxxx` và cấu trúc 13 bước nghiệp vụ |

## 2. Tài liệu kỹ thuật & kiến trúc phần mềm

| Nguồn | Mục đích tra cứu | Áp dụng vào workspace |
|---|---|---|
| [.NET 10 Support Policy & ASP.NET Core](https://learn.microsoft.com/en-us/aspnet/core) | Nền tảng `.NET 10 LTS`, Minimal API `/api/v1`, JWT Bearer & SignalR | `DienChiNhanh.Api`, `DienChiNhanh.Core`, `DienChiNhanh.Data` |
| [Entity Framework Core (SQL Server)](https://learn.microsoft.com/en-us/ef/core/) | Ánh xạ 18 bảng 3NF, Migrations, Transaction, `RowVersion`, Stored Procedure | `AppDbContext`, `DynamicAppDbContextFactory`, `SqlServerTestScope` |
| [Microsoft Edge WebView2 & WPF Printing](https://learn.microsoft.com/en-us/microsoft-edge/webview2/) | Nhúng React SPA đơn tệp vào WPF & xuất bản in `FlowDocument` A4 | `DienChiNhanh.Desktop`, `WebBridgeHandler`, `InvoicePrintPreviewWindow` |
| [React 19](https://react.dev) · [TypeScript](https://www.typescriptlang.org) · [Tailwind CSS v4](https://tailwindcss.com) | Giao diện quản trị WebUI & Cổng khách hàng | `DienChiNhanh.WebUI` (`vite-plugin-singlefile`) |
| [OWASP Top 10](https://owasp.org) | Phòng chống SQL Injection, XSS, CSRF, Brute-force, xác thực HMAC-SHA256 | Lockout 5 lần sai, BCrypt/PBKDF2, HMAC Webhook, Parameterized Query |
| [Antigravity Rules](https://antigravity.google/docs/rules/) · [Skills](https://antigravity.google/docs/skills/) | Chuẩn cấu trúc workspace và `.agents/skills/*/SKILL.md` | Quy trình làm việc của agent trong dự án |

> **Lưu ý:** Toàn bộ giao tiếp với 4 hệ thống ngoài thực tế (Đo xa AMR/AMI, Cổng HĐĐT Tổng cục Thuế/HSM, Ngân hàng VietQR/SFTP và Zalo OA/SMS/Email) trong phạm vi đồ án được mô phỏng bằng **Sandbox/Mock** nội bộ để demo và kiểm thử độc lập, không cần kết nối tài khoản sản xuất bên ngoài.
