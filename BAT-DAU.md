# Electricity bill ProMax (Điện Chi Nhánh) · Hướng dẫn Khởi động Workspace

## 1. Chuẩn bị môi trường trên Windows
- Cài đặt **.NET 10 SDK** (`10.0.404`), **Node.js** (để build `src/DienChiNhanh.WebUI`), **Microsoft SQL Server** (Local/SQLEXPRESS/LocalDB hoặc Cloud SQL Server) và **Microsoft Edge WebView2 Runtime** (có sẵn trên Windows 10/11).
- Kiểm tra nhanh trong PowerShell tại thư mục dự án:
  ```powershell
  dotnet --list-sdks
  node -v
  dotnet test DienChiNhanh.sln -c Release
  ```
- Mở đúng thư mục gốc `DienChiNhanh` (nơi chứa `AGENTS.md`, `DienChiNhanh.sln` và `.agents/`) trong Antigravity IDE.

## 2. Mẫu prompt bắt đầu triển khai Giai đoạn 5 (Đồng bộ báo cáo `N1.docx`)
Dán đoạn sau vào cuộc trò chuyện agent tại workspace:

> Đọc `AGENTS.md`, `PROMPT-TRIEN-KHAI.md`, `TIEN-DO.md` và 4 skill trong `.agents/skills/`. Nêu ngắn gọn hiện trạng `v4.2.0` và mục tiêu của pha `GĐ5.1`. Thực hiện lần lượt từ `GĐ5.1` đến `GĐ5.6` ngay trong workspace này: giữ nguyên kiến trúc `.NET 10` và các tính năng AI/OCR/SignalR/Auto-update đang có, nâng cấp CSDL lên 18 bảng 3NF + Stored Procedure, chuẩn hóa lõi tính tiền QĐ `2892/QĐ-BCT` (5 bậc / 3 khung giờ, VAT `8%`, quay vòng, tách kỳ đổi giá), hoàn thiện API `/api/v1`, WebUI + Mẫu in HĐĐT A4 và vượt qua toàn bộ 20 Test Cases (`TC01`–`TC20`) trên SQL Server thật. Cuối mỗi pha ghi kết quả chạy thật vào `TIEN-DO.md`.

## 3. Mẫu prompt tiếp tục ở phiên làm việc mới
> Đọc `TIEN-DO.md`, `AGENTS.md` và `PROMPT-TRIEN-KHAI.md`, kiểm tra trạng thái thật của workspace (`git status`, `dotnet test`) rồi hoàn thành pha `GĐ5.x` đang dở.

## 4. Phân công & chuẩn bị bảo vệ (Nhóm 1 – Lớp D 12.48.02)
- Giao việc theo phân công chính thức trong `docs/demo.md` (06 thành viên: Phan Văn Mỹ, Trần Minh Sáng, Nguyễn Văn An, Nguyễn Cao Đức Phát, Đinh Hải Kỳ, Nguyễn Khắc Thành – GVHD Vũ Bá Anh).
- Khi bảo vệ, chạy luồng trình diễn chuẩn trong `docs/demo.md` trên SQL Server sạch: bắt đầu từ cấu hình **QĐ 2892/QĐ-BCT** & hồ sơ `PE01001289` → ghi chỉ số & phúc tra bất thường `±30%` → tính tiền `921.348 đ` & ký số cấp mã CQT → thanh toán VietQR trên `/portal` & Webhook gạch nợ → xem Dashboard 12 tháng, Báo cáo thuế GTGT/tuổi nợ & Trợ lý AI Insights.
