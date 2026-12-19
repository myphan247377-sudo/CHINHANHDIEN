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

## 2. Trạng thái hiện tại (`v5.0.12`) & Mẫu prompt làm việc
*(Lộ trình `GĐ5.1` → `GĐ5.6` đã hoàn thành ở `v5.0.0`, và dự án đã được nâng cấp tiếp lên **`v5.0.12`** với kiểm soát thanh toán, phân quyền tra cứu hóa đơn, tính giá theo kỳ và địa chỉ chi nhánh thống nhất `FBU Hà Nội-31-DVH`, SePay tự động xác thực thanh toán, hỗ trợ khách hàng `0346 902 527`, Admin quản lý/đổi mật khẩu & xóa tài khoản dưới quyền, giới hạn SĐT 10 số, xem & xuất Hợp đồng đã ký, cùng pop-up thanh toán thành công / lịch sử / PDF xác nhận thanh toán. Khi cần rà soát hoặc tiếp tục phát triển, sử dụng mẫu prompt dưới đây.)*

> Đọc `AGENTS.md`, `README.md`, `TIEN-DO.md` và 4 skill trong `.agents/skills/`. Kiểm tra trạng thái hiện tại của workspace (`git status`, `dotnet test DienChiNhanh.sln -c Release`) ở phiên bản `v5.0.12`, sau đó thực hiện yêu cầu tiếp theo trong khi bảo toàn kiến trúc `.NET 10`, CSDL 21 thực thể 3NF, biểu giá QĐ `2892/QĐ-BCT` (`8%` VAT), OCR công tơ, VietQR + SePay, SignalR và Auto-update. Cuối phiên cập nhật kết quả chạy thật vào `TIEN-DO.md`.

## 3. Mẫu prompt tiếp tục ở phiên làm việc mới
> Đọc `TIEN-DO.md`, `AGENTS.md` và `PROMPT-TRIEN-KHAI.md`, kiểm tra trạng thái thật của workspace (`git status`, `dotnet test`) rồi hoàn thành pha `GĐ5.x` đang dở.

## 4. Phân công & chuẩn bị bảo vệ (Nhóm 1 – Lớp D 12.48.02)
- Giao việc theo phân công chính thức trong `docs/demo.md` (06 thành viên: Phan Văn Mỹ, Trần Minh Sáng, Nguyễn Văn An, Nguyễn Cao Đức Phát, Đinh Hải Kỳ, Nguyễn Khắc Thành – GVHD Vũ Bá Anh).
- Khi bảo vệ, chạy luồng trình diễn chuẩn trong `docs/demo.md` trên SQL Server sạch: bắt đầu từ cấu hình **QĐ 2892/QĐ-BCT** & hồ sơ `PE01001289` → ghi chỉ số (kèm OCR công tơ) & phúc tra bất thường `±30%` → tính tiền `921.348 đ` & ký số cấp mã CQT → thanh toán VietQR trên `/portal` hoặc trong tài khoản `khachhang` (đối soát SePay / Webhook) → xem Dashboard, Báo cáo thuế GTGT/tuổi nợ & Nhật ký Audit Log.
